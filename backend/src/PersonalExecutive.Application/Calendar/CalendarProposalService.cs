using Microsoft.Extensions.Logging;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Google;
using PersonalExecutive.Domain.Calendar;

namespace PersonalExecutive.Application.Calendar;

/// <summary>
/// The approval gate of a calendar event (D-012, the same single-use rule as an email draft,
/// D-011): edit while proposed, reject, and approve, which is the only path to Google.
/// <para>
/// Approve claims the proposal with one atomic conditional update (<c>proposed</c> →
/// <c>approving</c>) <b>before</b> calling Google, so two parallel approves create exactly one
/// event (the loser gets 409). The status becomes <c>created</c> with the Google event id only when
/// Google answered 2xx (or, after a 409, the event with our id really exists); otherwise it is
/// <c>failed</c> with a short error code and the answer never claims success (AI honesty). Any
/// other failure (an unclassified exception, or a cancellation) also ends the proposal as
/// <c>failed</c>, with <c>unknown_outcome</c> or <c>cancelled</c>, so it can never stay
/// <c>approving</c> forever.
/// </para>
/// </summary>
public interface ICalendarProposalService
{
    /// <summary>The proposals, newest first, optionally only one status.</summary>
    Task<IReadOnlyList<CalendarProposalResponse>> ListAsync(CalendarProposalStatus? status, CancellationToken cancellationToken);

    /// <summary>One proposal (with its conflict check), or null.</summary>
    Task<CalendarProposalResponse?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Stores a new proposal: nothing goes to Google.</summary>
    Task<CalendarProposalResponse> CreateAsync(
        CalendarProposalRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null);

    /// <summary>
    /// Stores a new proposal for a caller that knows who made it (the assistant tool sets
    /// <see cref="CalendarProposalSources.Assistant"/>, the REST endpoint keeps
    /// <see cref="CalendarProposalSources.User"/>). The same validation and the same stored row:
    /// nothing goes to Google, and the proposal is never approved here.
    /// <para>
    /// <paramref name="sourceRef"/> is what the proposal was made from (a plan block, D-016). It is
    /// written in the <b>same insert</b> as the proposal, so a caller racing another one for the same
    /// block fails as a whole (a UniqueConstraintViolationException) instead of leaving an unlinked
    /// row behind. The REST endpoint never passes one.
    /// </para>
    /// </summary>
    Task<CalendarProposalResponse> CreateAsync(
        CalendarProposalRequest request,
        string source,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null,
        string? sourceRef = null);

    /// <summary>Edits summary, description, location and times while the proposal is proposed (409 otherwise).</summary>
    Task<CalendarProposalResponse?> UpdateAsync(
        Guid id,
        CalendarProposalRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null);

    /// <summary>The user's approval: creates the Google event exactly once.</summary>
    Task<CalendarProposalDecisionResult> ApproveAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The user's refusal: nothing reaches Google.</summary>
    Task<CalendarProposalDecisionResult> RejectAsync(Guid id, CancellationToken cancellationToken);
}

/// <summary>The <see cref="ICalendarProposalService"/> implementation.</summary>
public sealed class CalendarProposalService(
    ICalendarProposalRepository proposals,
    ICalendarClient calendarClient,
    IAuditLog auditLog,
    IClock clock,
    CalendarOptions calendarOptions,
    ILogger<CalendarProposalService> logger) : ICalendarProposalService
{
    public const string CreatedMessage = "Event created in your Google Calendar. No invitations were sent.";

    public const string FailedMessage = "The event was not created in Google Calendar.";

    public const string RejectedMessage = "The proposal was rejected. Nothing was created in Google Calendar.";

    public const string CreatedAuditAction = "calendar.event.created";

    public const string RejectedAuditAction = "calendar.event.rejected";

    /// <summary>The error code when the Google call failed in a way nobody classified.</summary>
    public const string UnknownOutcomeErrorCode = "unknown_outcome";

    /// <summary>The error code when the Google call was cancelled or timed out.</summary>
    public const string CancelledErrorCode = "cancelled";

    /// <summary>The error code when a 409 id exists but the event cannot be read back.</summary>
    public const string ConflictUnresolvedErrorCode = "conflict_unresolved";

    public const string AuditActor = "user-approval";

    public async Task<IReadOnlyList<CalendarProposalResponse>> ListAsync(
        CalendarProposalStatus? status,
        CancellationToken cancellationToken)
    {
        var rows = await proposals.ListAsync(status, cancellationToken);
        var conflictCheck = await TryReadConflictsAsync(rows, cancellationToken);
        var timeZone = calendarOptions.ResolveTimeZone();

        return rows
            .Select(proposal => ToResponse(proposal, conflictCheck, timeZone))
            .ToArray();
    }

    public async Task<CalendarProposalResponse?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var proposal = await proposals.GetByIdAsync(id, cancellationToken);
        if (proposal is null)
        {
            return null;
        }

        var conflictCheck = await TryReadConflictsAsync([proposal], cancellationToken);
        return ToResponse(proposal, conflictCheck, calendarOptions.ResolveTimeZone());
    }

    public async Task<CalendarProposalResponse> CreateAsync(
        CalendarProposalRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null) =>
        await CreateAsync(request, CalendarProposalSources.User, cancellationToken, bindingErrors);

    public async Task<CalendarProposalResponse> CreateAsync(
        CalendarProposalRequest request,
        string source,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null,
        string? sourceRef = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);

        var now = clock.UtcNow;
        var input = CalendarProposalValidators.Validate(request, now, bindingErrors);

        var proposal = new CalendarEventProposal
        {
            Id = Guid.NewGuid(),
            Summary = input.Summary,
            Description = input.Description,
            Location = input.Location,
            Start = CalendarInstants.ToUtc(input.Start),
            End = CalendarInstants.ToUtc(input.End),
            TimeZone = calendarOptions.ResolveIanaId(),
            Status = CalendarProposalStatus.Proposed,
            Source = source,
            SourceRef = string.IsNullOrWhiteSpace(sourceRef) ? null : sourceRef,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };

        await proposals.AddAsync(proposal, cancellationToken);
        await proposals.SaveChangesAsync(cancellationToken);

        // Nothing went to Google: this is only a stored proposal.
        var conflictCheck = await TryReadConflictsAsync([proposal], cancellationToken);
        return ToResponse(proposal, conflictCheck, calendarOptions.ResolveTimeZone());
    }

    public async Task<CalendarProposalResponse?> UpdateAsync(
        Guid id,
        CalendarProposalRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        var proposal = await proposals.GetByIdAsync(id, cancellationToken);
        if (proposal is null)
        {
            return null;
        }

        // Only a proposed proposal can be edited; the validation still runs first so a bad body is a
        // 400 even for a decided proposal (all field errors at once).
        var now = clock.UtcNow;
        var input = CalendarProposalValidators.Validate(request, now, bindingErrors);
        if (proposal.Status != CalendarProposalStatus.Proposed)
        {
            throw new CalendarProposalNotProposedException();
        }

        proposal.Summary = input.Summary;
        proposal.Description = input.Description;
        proposal.Location = input.Location;
        proposal.Start = CalendarInstants.ToUtc(input.Start);
        proposal.End = CalendarInstants.ToUtc(input.End);
        proposal.UpdatedAtUtc = now;
        await proposals.SaveChangesAsync(cancellationToken);

        var conflictCheck = await TryReadConflictsAsync([proposal], cancellationToken);
        return ToResponse(proposal, conflictCheck, calendarOptions.ResolveTimeZone());
    }

    public async Task<CalendarProposalDecisionResult> ApproveAsync(Guid id, CancellationToken cancellationToken)
    {
        // The claim: one conditional UPDATE. The second of two parallel approves changes 0 rows.
        if (!await proposals.TryTransitionAsync(id, CalendarProposalStatus.Proposed, CalendarProposalStatus.Approving, clock.UtcNow, cancellationToken))
        {
            return await ExplainAsync(id, cancellationToken);
        }

        var proposal = await proposals.GetByIdAsync(id, cancellationToken)
            ?? throw new InvalidOperationException("The claimed proposal disappeared.");

        var insert = new CalendarEventInsert(
            Id: proposal.GoogleEventIdForInsert,
            Summary: proposal.Summary,
            Description: proposal.Description,
            Location: proposal.Location,
            Start: proposal.Start,
            End: proposal.End,
            TimeZone: proposal.TimeZone);

        CalendarEvent created;
        try
        {
            created = await calendarClient.InsertEventAsync(insert, cancellationToken);
        }
        catch (CalendarEventAlreadyExistsException)
        {
            // A retry after a timeout: our id exists, so read it back before claiming anything.
            var existing = await calendarClient.GetEventAsync(insert.Id, cancellationToken);
            if (existing is null)
            {
                await proposals.SetOutcomeAsync(
                    id,
                    CalendarProposalStatus.Failed,
                    googleEventId: null,
                    htmlLink: null,
                    ConflictUnresolvedErrorCode,
                    clock.UtcNow,
                    CancellationToken.None);

                return CalendarProposalDecisionResult.Success(
                    new CalendarProposalDecisionResponse(id, CalendarProposalStatus.Failed, null, null, ConflictUnresolvedErrorCode, FailedMessage));
            }

            return await MarkCreatedAsync(proposal, existing.Id, existing.HtmlLink, cancellationToken);
        }
        catch (OperationCanceledException exception)
        {
            // The request was cancelled or timed out while Google was called: the event may or may
            // not exist, so the row must not stay "approving" forever. The update uses
            // CancellationToken.None because the request token is already cancelled.
            await proposals.SetOutcomeAsync(
                id,
                CalendarProposalStatus.Failed,
                googleEventId: null,
                htmlLink: null,
                CancelledErrorCode,
                clock.UtcNow,
                CancellationToken.None);

            logger.LogWarning("Calendar proposal {ProposalId}: the Google call was cancelled ({ExceptionType}).", id, exception.GetType().Name);
            throw;
        }
        catch (Exception exception) when (IsClassifiedGoogleFailure(exception))
        {
            var code = exception switch
            {
                CalendarRequestException request => request.ErrorCode,
                CalendarUnavailableException => "calendar_unavailable",
                CalendarTooManyPagesException => "calendar_too_many_pages",
                GoogleReconnectRequiredException reconnect => reconnect.ErrorCode ?? "reconnect_required",
                GoogleNotConfiguredException => "not_configured",
                GoogleTokenException token => token.ErrorCode ?? "token_error",
                _ => exception.GetType().Name,
            };

            await proposals.SetOutcomeAsync(
                id,
                CalendarProposalStatus.Failed,
                googleEventId: null,
                htmlLink: null,
                code,
                clock.UtcNow,
                CancellationToken.None);

            logger.LogWarning("Calendar proposal {ProposalId}: Google did not create the event ({ErrorCode}).", id, code);

            return CalendarProposalDecisionResult.Success(
                new CalendarProposalDecisionResponse(id, CalendarProposalStatus.Failed, null, null, code, FailedMessage));
        }
        catch (Exception exception)
        {
            // Any other failure: the outcome is unknown, so the proposal is failed with a fixed code
            // (never the exception message) and the error is rethrown to the API's normal handling.
            await proposals.SetOutcomeAsync(
                id,
                CalendarProposalStatus.Failed,
                googleEventId: null,
                htmlLink: null,
                UnknownOutcomeErrorCode,
                clock.UtcNow,
                CancellationToken.None);

            logger.LogWarning("Calendar proposal {ProposalId}: unknown Google outcome ({ExceptionType}).", id, exception.GetType().Name);
            throw;
        }

        // Google returned 2xx: the event exists there now.
        return await MarkCreatedAsync(proposal, created.Id, created.HtmlLink, cancellationToken);
    }

    public async Task<CalendarProposalDecisionResult> RejectAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!await proposals.TryTransitionAsync(id, CalendarProposalStatus.Proposed, CalendarProposalStatus.Rejected, clock.UtcNow, cancellationToken))
        {
            return await ExplainAsync(id, cancellationToken);
        }

        await auditLog.RecordAsync(
            new AuditEntry(AuditActor, RejectedAuditAction, id.ToString(), "rejected"),
            cancellationToken);

        return CalendarProposalDecisionResult.Success(
            new CalendarProposalDecisionResponse(id, CalendarProposalStatus.Rejected, null, null, null, RejectedMessage));
    }

    /// <summary>Records a confirmed creation (ids only in the audit) and answers honestly.</summary>
    private async Task<CalendarProposalDecisionResult> MarkCreatedAsync(
        CalendarEventProposal proposal,
        string googleEventId,
        string? htmlLink,
        CancellationToken cancellationToken)
    {
        await proposals.SetOutcomeAsync(
            proposal.Id,
            CalendarProposalStatus.Created,
            googleEventId,
            htmlLink,
            errorCode: null,
            clock.UtcNow,
            cancellationToken);

        await auditLog.RecordAsync(
            new AuditEntry(
                AuditActor,
                CreatedAuditAction,
                proposal.Id.ToString(),
                "created",
                $$"""{"googleEventId":"{{googleEventId}}"}"""),
            cancellationToken);

        logger.LogInformation("Calendar proposal {ProposalId}: created in Google Calendar.", proposal.Id);

        return CalendarProposalDecisionResult.Success(
            new CalendarProposalDecisionResponse(proposal.Id, CalendarProposalStatus.Created, googleEventId, htmlLink, null, CreatedMessage));
    }

    /// <summary>Turns a lost race (or a missing id) into the right failure.</summary>
    private async Task<CalendarProposalDecisionResult> ExplainAsync(Guid id, CancellationToken cancellationToken)
    {
        var existing = await proposals.GetByIdAsync(id, cancellationToken);
        return existing is null
            ? CalendarProposalDecisionResult.Fail(CalendarProposalFailure.NotFound)
            : CalendarProposalDecisionResult.Fail(CalendarProposalFailure.NotProposed);
    }

    /// <summary>The failures the approve path records as a classified Google failure.</summary>
    private static bool IsClassifiedGoogleFailure(Exception exception) =>
        exception is CalendarUnavailableException
            or CalendarTooManyPagesException
            or CalendarRequestException
            or GoogleReconnectRequiredException
            or GoogleNotConfiguredException
            or GoogleTokenException;

    /// <summary>
    /// The busy events overlapping the given proposals, read once (an empty window when there are
    /// none). A Calendar failure here never fails the request: the conflict check is a hint, so it
    /// degrades to "unavailable" (D-012).
    /// </summary>
    private async Task<ConflictCheckResult> TryReadConflictsAsync(
        IReadOnlyList<CalendarEventProposal> proposalsToCheck,
        CancellationToken cancellationToken)
    {
        if (proposalsToCheck.Count == 0)
        {
            return ConflictCheckResult.Checked(Array.Empty<CalendarEvent>());
        }

        var from = proposalsToCheck.Min(proposal => proposal.Start);
        var to = proposalsToCheck.Max(proposal => proposal.End);

        try
        {
            var events = await calendarClient.ListEventsAsync(from, to, cancellationToken);
            return ConflictCheckResult.Checked(events);
        }
        catch (Exception exception) when (
            exception is CalendarUnavailableException
                or CalendarTooManyPagesException
                or CalendarRequestException
                or CalendarPermissionMissingException
                or GoogleReconnectRequiredException
                or GoogleNotConfiguredException
                or GoogleTokenException)
        {
            logger.LogInformation("Calendar {Operation}: the conflict check is unavailable.", "check proposal conflicts");
            return ConflictCheckResult.Unavailable();
        }
    }

    private static IReadOnlyList<ProposalConflictEntry> ConflictsFor(
        CalendarEventProposal proposal,
        ConflictCheckResult conflictCheck) =>
        conflictCheck.Events is null
            ? []
            : CalendarConflicts
                .BusyOverlapping(conflictCheck.Events, proposal.Start, proposal.End)
                .Select(calendarEvent => new ProposalConflictEntry(calendarEvent.Id, calendarEvent.Summary))
                .ToArray();

    internal static CalendarProposalResponse ToResponse(
        CalendarEventProposal proposal,
        ConflictCheckResult conflictCheck,
        TimeZoneInfo timeZone)
    {
        var conflictsWith = ConflictsFor(proposal, conflictCheck);

        // The stored instants are UTC; the user reads them in the calendar's zone (same instant).
        return new CalendarProposalResponse(
            proposal.Id,
            proposal.Summary,
            proposal.Description,
            proposal.Location,
            CalendarInstants.ToZone(proposal.Start, timeZone),
            CalendarInstants.ToZone(proposal.End, timeZone),
            proposal.TimeZone,
            proposal.Status,
            proposal.GoogleEventId,
            proposal.HtmlLink,
            proposal.ErrorCode,
            proposal.Source,
            proposal.CreatedAtUtc,
            proposal.UpdatedAtUtc,
            conflictsWith,
            proposal.Status != CalendarProposalStatus.Proposed
                ? ProposalConflictCheck.NotChecked
                : conflictCheck.Events is null
                    ? ProposalConflictCheck.Unavailable
                    : ProposalConflictCheck.Checked);
    }
}

/// <summary>The result of one conflict read: the events, or null when Calendar could not be read.</summary>
internal sealed record ConflictCheckResult(IReadOnlyList<CalendarEvent>? Events)
{
    public static ConflictCheckResult Checked(IReadOnlyList<CalendarEvent> events) => new(Events: events);

    public static ConflictCheckResult Unavailable() => new(Events: null);
}

/// <summary>
/// A proposal that is no longer proposed was edited or decided again: the API answers 409 and
/// nothing changes.
/// </summary>
public sealed class CalendarProposalNotProposedException()
    : Exception("The proposal is not proposed any more: it was already approved or rejected.");
