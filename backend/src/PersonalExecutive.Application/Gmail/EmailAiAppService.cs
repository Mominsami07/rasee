using Microsoft.Extensions.Logging;
using PersonalExecutive.Application.Assistant;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Domain.Gmail;

namespace PersonalExecutive.Application.Gmail;

/// <summary>
/// The three email AI jobs on one explicitly selected message or thread (D-009): summarize,
/// propose action items and suggest a reply draft.
/// <para>
/// Every AI call goes through <see cref="EmailAiService"/> (no tools, the email quoted as data).
/// The email id is checked and the message or thread is read with <see cref="IGmailClient"/> only
/// for that id: the inbox is never sent, and nothing is sent for several messages at once.
/// Logging: the job, the kind, the id, the duration and the outcome only (never the email text,
/// the summary or the draft).
/// </para>
/// </summary>
public interface IEmailAiAppService
{
    /// <summary>Summary of one message or thread, stored (latest wins for the GET).</summary>
    Task<EmailSummaryResponse> SummarizeMessageAsync(string messageId, CancellationToken cancellationToken);

    Task<EmailSummaryResponse> SummarizeThreadAsync(string threadId, CancellationToken cancellationToken);

    /// <summary>The latest stored summary of one message, or null (404).</summary>
    Task<EmailSummaryResponse?> GetMessageSummaryAsync(string messageId, CancellationToken cancellationToken);

    Task<EmailSummaryResponse?> GetThreadSummaryAsync(string threadId, CancellationToken cancellationToken);

    /// <summary>Action-item proposals of one message (nothing is stored, no task exists).</summary>
    Task<ActionItemsResponse> ProposeActionItemsAsync(string messageId, CancellationToken cancellationToken);

    /// <summary>A reply draft suggestion in status <c>proposed</c> (nothing reaches Gmail).</summary>
    Task<EmailDraftResponse> SuggestReplyDraftAsync(string messageId, CancellationToken cancellationToken);
}

/// <summary>The <see cref="IEmailAiAppService"/> implementation.</summary>
public sealed class EmailAiAppService(
    IGmailClient gmailClient,
    EmailAiService emailAi,
    IEmailSummaryRepository summaries,
    IEmailDraftRepository drafts,
    IAuditLog auditLog,
    IClock clock,
    ILogger<EmailAiAppService> logger) : IEmailAiAppService
{
    public const string AuditAction = "gmail.summary";

    public const string AuditActor = "user";

    public async Task<EmailSummaryResponse> SummarizeMessageAsync(string messageId, CancellationToken cancellationToken)
    {
        var message = await ReadMessageAsync(messageId, cancellationToken);
        return await SummarizeAsync(EmailSummaryKinds.Message, message.Id, EmailPromptPayload.Limit(
            EmailPromptPayload.FormatMessage(message), emailAi.MaxChars), cancellationToken);
    }

    public async Task<EmailSummaryResponse> SummarizeThreadAsync(string threadId, CancellationToken cancellationToken)
    {
        var thread = await ReadThreadAsync(threadId, cancellationToken);
        return await SummarizeAsync(EmailSummaryKinds.Thread, thread.Id, EmailPromptPayload.FormatThread(
            thread.Messages, emailAi.MaxChars), cancellationToken);
    }

    public async Task<EmailSummaryResponse?> GetMessageSummaryAsync(string messageId, CancellationToken cancellationToken) =>
        await ReadStoredAsync(messageId, EmailSummaryKinds.Message, gmailClient.Mode, cancellationToken);

    public async Task<EmailSummaryResponse?> GetThreadSummaryAsync(string threadId, CancellationToken cancellationToken) =>
        await ReadStoredAsync(threadId, EmailSummaryKinds.Thread, gmailClient.Mode, cancellationToken);

    public async Task<ActionItemsResponse> ProposeActionItemsAsync(string messageId, CancellationToken cancellationToken)
    {
        var message = await ReadMessageAsync(messageId, cancellationToken);
        var text = EmailPromptPayload.Limit(EmailPromptPayload.FormatMessage(message), emailAi.MaxChars);

        var started = clock.UtcNow;
        var answer = await emailAi.CompleteAsync(EmailAiJob.ActionItems, text, cancellationToken);
        var items = ActionItemParser.Parse(answer);

        logger.LogInformation(
            "Email AI action items: id {GmailId}, {Count} item(s), {DurationMs} ms.",
            message.Id,
            items.Count,
            (long)(clock.UtcNow - started).TotalMilliseconds);

        return new ActionItemsResponse(
            items.Select(item => new ActionItemDto(item.Title, item.DueDate, item.Notes)).ToArray(),
            gmailClient.Mode);
    }

    public async Task<EmailDraftResponse> SuggestReplyDraftAsync(string messageId, CancellationToken cancellationToken)
    {
        var message = await ReadMessageAsync(messageId, cancellationToken);
        var text = EmailPromptPayload.Limit(EmailPromptPayload.FormatMessage(message), emailAi.MaxChars);

        var started = clock.UtcNow;
        var suggestion = await emailAi.CompleteAsync(EmailAiJob.ReplyDraft, text, cancellationToken);

        var now = clock.UtcNow;
        var draft = new EmailDraft
        {
            Id = Guid.NewGuid(),
            ThreadId = message.ThreadId,
            InReplyToMessageId = message.Id,
            InReplyToMessageIdHeader = message.MessageIdHeader,
            To = message.From.Address,
            Subject = ReplySubject(message.Subject),
            Body = suggestion,
            Status = EmailDraftStatus.Proposed,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };

        await drafts.AddAsync(draft, cancellationToken);
        await drafts.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Email AI reply draft: id {GmailId}, draft {DraftId}, {DurationMs} ms.",
            message.Id,
            draft.Id,
            (long)(now - started).TotalMilliseconds);

        return ToResponse(draft);
    }

    /// <summary>
    /// <c>"Re: " + subject</c> unless the subject already starts with a reply prefix
    /// (<c>Re:</c>, case-insensitive, with optional surrounding spaces).
    /// </summary>
    public static string ReplySubject(string subject)
    {
        ArgumentNullException.ThrowIfNull(subject);

        var trimmed = subject.Trim();
        return trimmed.StartsWith("Re:", StringComparison.OrdinalIgnoreCase)
            ? trimmed
            : $"Re: {trimmed}".TrimEnd();
    }

    /// <summary>A draft as the API returns it.</summary>
    public static EmailDraftResponse ToResponse(EmailDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);

        return new EmailDraftResponse(
            draft.Id,
            draft.ThreadId,
            draft.InReplyToMessageId,
            draft.To,
            draft.Subject,
            draft.Body,
            draft.Status,
            draft.CreatedAtUtc);
    }

    /// <summary>Reads the one selected message; a missing id is a 404, a bad id a 400.</summary>
    private async Task<GmailMessageDetail> ReadMessageAsync(string messageId, CancellationToken cancellationToken)
    {
        EnsureValidId(messageId);

        return await gmailClient.GetMessageAsync(messageId, cancellationToken)
            ?? throw new GmailNotFoundException($"No message with id '{messageId}' exists.");
    }

    /// <summary>Reads the one selected thread; a missing id is a 404, a bad id a 400.</summary>
    private async Task<GmailThread> ReadThreadAsync(string threadId, CancellationToken cancellationToken)
    {
        EnsureValidId(threadId);

        return await gmailClient.GetThreadAsync(threadId, cancellationToken)
            ?? throw new GmailNotFoundException($"No thread with id '{threadId}' exists.");
    }

    private static void EnsureValidId(string id)
    {
        if (!GmailIds.IsValid(id))
        {
            throw new ValidationException(new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                [GmailFieldNames.Id] = [$"Message and thread ids are 1 to {GmailIds.MaxLength} characters of letters and digits."],
            });
        }
    }

    private async Task<EmailSummaryResponse> SummarizeAsync(
        string kind,
        string gmailId,
        string emailText,
        CancellationToken cancellationToken)
    {
        var started = clock.UtcNow;
        var answer = await emailAi.CompleteAsync(EmailAiJob.Summary, emailText, cancellationToken);
        var now = clock.UtcNow;

        var summary = new EmailSummary
        {
            Id = Guid.NewGuid(),
            GmailId = gmailId,
            Kind = kind,
            Text = answer,
            Model = emailAi.Model,
            CreatedAtUtc = now,
        };

        await summaries.AddAsync(summary, cancellationToken);
        await summaries.SaveChangesAsync(cancellationToken);

        // The audit entry names the id only: no subject, address or summary text.
        await auditLog.RecordAsync(new AuditEntry(AuditActor, AuditAction, gmailId, "created", $$"""{"kind":"{{kind}}"}"""), cancellationToken);

        logger.LogInformation(
            "Email AI summary: kind {Kind}, id {GmailId}, {Characters} characters, {DurationMs} ms.",
            kind,
            gmailId,
            answer.Length,
            (long)(now - started).TotalMilliseconds);

        return new EmailSummaryResponse(summary.Text, summary.Model, summary.CreatedAtUtc, gmailClient.Mode);
    }

    private async Task<EmailSummaryResponse?> ReadStoredAsync(
        string gmailId,
        string kind,
        string mode,
        CancellationToken cancellationToken)
    {
        EnsureValidId(gmailId);

        var stored = await summaries.GetLatestAsync(gmailId, kind, cancellationToken);
        return stored is null ? null : new EmailSummaryResponse(stored.Text, stored.Model, stored.CreatedAtUtc, mode);
    }
}

/// <summary>
/// A Gmail message or thread id that Gmail does not have: the API answers 404 problem details.
/// </summary>
public sealed class GmailNotFoundException(string message) : Exception(message);
