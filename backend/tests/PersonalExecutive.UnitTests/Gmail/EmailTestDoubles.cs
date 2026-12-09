using PersonalExecutive.Application.Gmail;
using PersonalExecutive.Domain.Gmail;

namespace PersonalExecutive.UnitTests.Gmail;

/// <summary>
/// Synthetic email data and in-memory ports for the email AI and draft tests. Every address is at
/// example.com and every text is fiction: the tests never touch real mail and never use the network.
/// </summary>
internal static class EmailSamples
{
    public static readonly DateTimeOffset Date = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    public static GmailMessageDetail Message(
        string id = "m1",
        string threadId = "t1",
        string fromName = "Jane Roe",
        string fromAddress = "jane.roe@example.com",
        string subject = "Quarterly plan",
        string body = "Here is the draft plan for next quarter.",
        DateTimeOffset? date = null,
        string? messageIdHeader = "<message-1@example.com>") =>
        new(
            id,
            threadId,
            new GmailAddress(fromName, fromAddress),
            [new GmailAddress(string.Empty, "demo.user@example.com")],
            [],
            subject,
            date ?? Date,
            "snippet",
            [GmailLabels.Inbox],
            Unread: false,
            new GmailImportance(GmailImportanceLevels.Normal, []),
            body,
            GmailBodySources.Plain,
            BodyTruncated: false,
            [],
            messageIdHeader);
}

/// <summary>
/// An <see cref="IGmailClient"/> for the email AI and draft tests: it answers the queued messages
/// and threads, records every call (so a test can count the Gmail draft creations) and can fail
/// the draft creation with a chosen exception.
/// </summary>
internal sealed class TestGmailClient : IGmailClient
{
    private readonly Dictionary<string, GmailMessageDetail> _messages = new(StringComparer.Ordinal);
    private readonly Dictionary<string, GmailThread> _threads = new(StringComparer.Ordinal);

    public List<string> Calls { get; } = [];

    public int DraftCount => Calls.Count(call => call == "draft");

    /// <summary>When set, CreateDraftAsync throws it instead of succeeding.</summary>
    public Exception? DraftFailure { get; set; }

    /// <summary>Awaitable gate: while set, a draft creation waits for it (to force an overlap).</summary>
    public TaskCompletionSource? DraftGate { get; set; }

    public string Mode => GmailModes.Fake;

    public TestGmailClient With(GmailMessageDetail message)
    {
        _messages[message.Id] = message;
        _threads[message.ThreadId] = new GmailThread(message.ThreadId, [message]);
        return this;
    }

    public TestGmailClient WithThread(GmailThread thread)
    {
        _threads[thread.Id] = thread;
        return this;
    }

    public Task<GmailListResult> ListMessagesAsync(GmailListQuery query, CancellationToken cancellationToken)
    {
        Calls.Add("list");
        return Task.FromResult(new GmailListResult([], null));
    }

    public Task<GmailMessageDetail?> GetMessageAsync(string id, CancellationToken cancellationToken)
    {
        Calls.Add("message");
        return Task.FromResult(_messages.TryGetValue(id, out var message) ? message : null);
    }

    public Task<GmailThread?> GetThreadAsync(string id, CancellationToken cancellationToken)
    {
        Calls.Add("thread");
        return Task.FromResult(_threads.TryGetValue(id, out var thread) ? thread : null);
    }

    public Task<GmailProfile> GetProfileAsync(CancellationToken cancellationToken)
    {
        Calls.Add("profile");
        return Task.FromResult(new GmailProfile("demo.user@example.com"));
    }

    public async Task<string> CreateDraftAsync(
        string to,
        string subject,
        string body,
        string? threadId,
        string? inReplyToMessageIdHeader,
        CancellationToken cancellationToken)
    {
        Calls.Add("draft");
        if (DraftGate is { } gate)
        {
            await gate.Task;
        }

        if (DraftFailure is { } failure)
        {
            throw failure;
        }

        CreatedDrafts.Add((to, subject, body, threadId, inReplyToMessageIdHeader));
        return $"gmail-draft-{CreatedDrafts.Count}";
    }

    public List<(string To, string Subject, string Body, string? ThreadId, string? InReplyTo)> CreatedDrafts { get; } = [];
}

/// <summary>
/// In-memory <see cref="IEmailDraftRepository"/> with the same single-use rule as the SQL
/// implementation: only a draft in the expected status can be moved, once.
/// </summary>
internal sealed class FakeEmailDraftRepository : IEmailDraftRepository
{
    public List<EmailDraft> Items { get; } = [];

    public Task AddAsync(EmailDraft draft, CancellationToken cancellationToken)
    {
        Items.Add(draft);
        return Task.CompletedTask;
    }

    public Task<EmailDraft?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Items.FirstOrDefault(item => item.Id == id));

    public Task<IReadOnlyList<EmailDraft>> ListAsync(EmailDraftStatus? status, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EmailDraft>>(
            Items.Where(item => status is null || item.Status == status)
                .OrderByDescending(item => item.CreatedAtUtc)
                .ToArray());

    public Task<bool> TryTransitionAsync(
        Guid id,
        EmailDraftStatus expected,
        EmailDraftStatus next,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var item = Items.FirstOrDefault(candidate => candidate.Id == id);
        if (item is null || item.Status != expected)
        {
            return Task.FromResult(false);
        }

        item.Status = next;
        item.UpdatedAtUtc = now;
        return Task.FromResult(true);
    }

    public Task SetOutcomeAsync(
        Guid id,
        EmailDraftStatus status,
        string? gmailDraftId,
        string? errorCode,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var item = Items.FirstOrDefault(candidate => candidate.Id == id);
        if (item is not null)
        {
            item.Status = status;
            item.GmailDraftId = gmailDraftId;
            item.ErrorCode = errorCode;
            item.UpdatedAtUtc = now;
        }

        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>In-memory <see cref="IEmailSummaryRepository"/> (latest by creation time).</summary>
internal sealed class FakeEmailSummaryRepository : IEmailSummaryRepository
{
    public List<EmailSummary> Items { get; } = [];

    public Task AddAsync(EmailSummary summary, CancellationToken cancellationToken)
    {
        Items.Add(summary);
        return Task.CompletedTask;
    }

    public Task<EmailSummary?> GetLatestAsync(string gmailId, string kind, CancellationToken cancellationToken) =>
        Task.FromResult(Items
            .Where(item => item.GmailId == gmailId && item.Kind == kind)
            .OrderByDescending(item => item.CreatedAtUtc)
            .FirstOrDefault());

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
