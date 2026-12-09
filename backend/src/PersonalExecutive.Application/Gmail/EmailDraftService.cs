using Microsoft.Extensions.Logging;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Google;
using PersonalExecutive.Domain.Gmail;

namespace PersonalExecutive.Application.Gmail;

/// <summary>
/// The approval gate of an email draft (D-011, the same single-use rule as an assistant action):
/// edit while proposed, reject, and approve, which is the only path to Gmail.
/// <para>
/// Approve claims the draft with one atomic conditional update (<c>proposed</c> →
/// <c>approving</c>) <b>before</b> calling Gmail, so two parallel approves create exactly one Gmail
/// draft (the loser gets 409). The status becomes <c>created</c> with the Gmail draft id only when
/// Gmail answered 2xx with an id; otherwise it is <c>failed</c> with a short error code and the
/// answer never claims success (AI honesty). Any other failure (an unclassified exception, or a
/// cancellation) also ends the draft as <c>failed</c>, with <c>unknown_outcome</c> or
/// <c>cancelled</c>, so it can never stay <c>approving</c> forever.
/// </para>
/// </summary>
public interface IEmailDraftService
{
    /// <summary>The drafts, newest first, optionally only one status.</summary>
    Task<IReadOnlyList<EmailDraftResponse>> ListAsync(EmailDraftStatus? status, CancellationToken cancellationToken);

    Task<EmailDraftResponse?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Edits to, subject and body while the draft is proposed (409 otherwise).</summary>
    Task<EmailDraftResponse?> UpdateAsync(
        Guid id,
        UpdateEmailDraftRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null);

    /// <summary>The user's approval: creates the Gmail draft exactly once.</summary>
    Task<EmailDraftDecisionResult> ApproveAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The user's refusal: nothing reaches Gmail.</summary>
    Task<EmailDraftDecisionResult> RejectAsync(Guid id, CancellationToken cancellationToken);
}

/// <summary>The <see cref="IEmailDraftService"/> implementation.</summary>
public sealed class EmailDraftService(
    IEmailDraftRepository drafts,
    IGmailClient gmailClient,
    IAuditLog auditLog,
    IClock clock,
    ILogger<EmailDraftService> logger) : IEmailDraftService
{
    public const string CreatedMessage = "Draft saved in Gmail. It was not sent.";

    public const string FailedMessage = "The draft was not created in Gmail.";

    public const string RejectedMessage = "The draft was rejected. Nothing was created in Gmail.";

    public const string CreatedAuditAction = "gmail.draft.created";

    public const string RejectedAuditAction = "gmail.draft.rejected";

    /// <summary>The error code when the Gmail call failed in a way nobody classified.</summary>
    public const string UnknownOutcomeErrorCode = "unknown_outcome";

    /// <summary>The error code when the Gmail call was cancelled or timed out.</summary>
    public const string CancelledErrorCode = "cancelled";

    public const string AuditActor = "user-approval";

    public async Task<IReadOnlyList<EmailDraftResponse>> ListAsync(EmailDraftStatus? status, CancellationToken cancellationToken) =>
        (await drafts.ListAsync(status, cancellationToken)).Select(EmailAiAppService.ToResponse).ToArray();

    public async Task<EmailDraftResponse?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var draft = await drafts.GetByIdAsync(id, cancellationToken);
        return draft is null ? null : EmailAiAppService.ToResponse(draft);
    }

    public async Task<EmailDraftResponse?> UpdateAsync(
        Guid id,
        UpdateEmailDraftRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        var draft = await drafts.GetByIdAsync(id, cancellationToken);
        if (draft is null)
        {
            return null;
        }

        // Only a proposed draft can be edited; the validation still runs first so a bad body is a
        // 400 even for a decided draft (all field errors at once).
        var input = EmailDraftValidators.ValidateDraft(request.To, request.Subject, request.Body, bindingErrors);
        if (draft.Status != EmailDraftStatus.Proposed)
        {
            throw new EmailDraftNotProposedException();
        }

        draft.To = input.To;
        draft.Subject = input.Subject;
        draft.Body = input.Body;
        draft.UpdatedAtUtc = clock.UtcNow;
        await drafts.SaveChangesAsync(cancellationToken);

        return EmailAiAppService.ToResponse(draft);
    }

    public async Task<EmailDraftDecisionResult> ApproveAsync(Guid id, CancellationToken cancellationToken)
    {
        // The claim: one conditional UPDATE. The second of two parallel approves changes 0 rows.
        if (!await drafts.TryTransitionAsync(id, EmailDraftStatus.Proposed, EmailDraftStatus.Approving, clock.UtcNow, cancellationToken))
        {
            return await ExplainAsync(id, cancellationToken);
        }

        var draft = await drafts.GetByIdAsync(id, cancellationToken)
            ?? throw new InvalidOperationException("The claimed draft disappeared.");

        string gmailDraftId;
        try
        {
            gmailDraftId = await gmailClient.CreateDraftAsync(
                draft.To,
                draft.Subject,
                draft.Body,
                draft.ThreadId,
                draft.InReplyToMessageIdHeader,
                cancellationToken);
        }
        catch (Exception exception) when (
            exception is not OperationCanceledException
            && exception is GmailDraftException
                or GmailUnavailableException
                or GoogleReconnectRequiredException
                or GoogleNotConfiguredException
                or GoogleTokenException)
        {
            // Gmail did not confirm: the draft is failed, with a code only (never the body).
            var code = exception is GmailDraftException draftException
                ? draftException.ErrorCode
                : exception.GetType().Name;

            await drafts.SetOutcomeAsync(id, EmailDraftStatus.Failed, gmailDraftId: null, code, clock.UtcNow, cancellationToken);

            logger.LogWarning(
                "Email draft {DraftId}: Gmail did not create it ({ErrorCode}).",
                id,
                code);

            return EmailDraftDecisionResult.Success(new EmailDraftDecisionResponse(id, EmailDraftStatus.Failed, null, code, FailedMessage));
        }
        catch (OperationCanceledException exception)
        {
            // The request was cancelled or timed out while Gmail was called: the draft may or may
            // not exist there, so the row must not stay "approving" forever. The update uses
            // CancellationToken.None because the request token is already cancelled.
            await drafts.SetOutcomeAsync(
                id,
                EmailDraftStatus.Failed,
                gmailDraftId: null,
                CancelledErrorCode,
                clock.UtcNow,
                CancellationToken.None);

            logger.LogWarning(
                "Email draft {DraftId}: the Gmail call was cancelled ({ExceptionType}).",
                id,
                exception.GetType().Name);

            throw;
        }
        catch (Exception exception)
        {
            // Any other failure (a transport error, a JSON error, ...): the outcome is unknown, so
            // the draft is failed with a fixed code (never the exception message) and the error is
            // rethrown to the API's normal handling. Success is never reported.
            await drafts.SetOutcomeAsync(
                id,
                EmailDraftStatus.Failed,
                gmailDraftId: null,
                UnknownOutcomeErrorCode,
                clock.UtcNow,
                cancellationToken);

            logger.LogWarning(
                "Email draft {DraftId}: unknown Gmail outcome ({ExceptionType}).",
                id,
                exception.GetType().Name);

            throw;
        }

        // Gmail returned 2xx: the draft exists there now.
        await drafts.SetOutcomeAsync(id, EmailDraftStatus.Created, gmailDraftId, errorCode: null, clock.UtcNow, cancellationToken);

        await auditLog.RecordAsync(
            new AuditEntry(AuditActor, CreatedAuditAction, id.ToString(), "created", $$"""{"gmailDraftId":"{{gmailDraftId}}"}"""),
            cancellationToken);

        logger.LogInformation("Email draft {DraftId}: created in Gmail.", id);

        return EmailDraftDecisionResult.Success(new EmailDraftDecisionResponse(id, EmailDraftStatus.Created, gmailDraftId, null, CreatedMessage));
    }

    public async Task<EmailDraftDecisionResult> RejectAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!await drafts.TryTransitionAsync(id, EmailDraftStatus.Proposed, EmailDraftStatus.Rejected, clock.UtcNow, cancellationToken))
        {
            return await ExplainAsync(id, cancellationToken);
        }

        await auditLog.RecordAsync(
            new AuditEntry(AuditActor, RejectedAuditAction, id.ToString(), "rejected"),
            cancellationToken);

        return EmailDraftDecisionResult.Success(new EmailDraftDecisionResponse(id, EmailDraftStatus.Rejected, null, null, RejectedMessage));
    }

    /// <summary>Turns a lost race (or a missing id) into the right failure.</summary>
    private async Task<EmailDraftDecisionResult> ExplainAsync(Guid id, CancellationToken cancellationToken)
    {
        var existing = await drafts.GetByIdAsync(id, cancellationToken);
        return existing is null
            ? EmailDraftDecisionResult.Fail(EmailDraftFailure.NotFound)
            : EmailDraftDecisionResult.Fail(EmailDraftFailure.NotProposed);
    }
}

/// <summary>
/// A draft that is no longer proposed was edited or decided again: the API answers 409 and
/// nothing changes.
/// </summary>
public sealed class EmailDraftNotProposedException()
    : Exception("The draft is not proposed any more: it was already approved or rejected.");
