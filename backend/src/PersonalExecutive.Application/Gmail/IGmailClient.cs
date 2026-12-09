using System.Text.RegularExpressions;

namespace PersonalExecutive.Application.Gmail;

/// <summary>
/// The Gmail calls of the app (D-009), implemented by <c>GmailClient</c> (live, Infrastructure)
/// and <c>FakeGmailClient</c> (demo data when Google is not configured).
/// <para>
/// The reads, plus <b>one</b> write: <see cref="CreateDraftAsync"/> (<c>POST drafts</c>). There is
/// deliberately no send, modify, trash or delete method: the granted <c>gmail.compose</c> scope
/// would permit sending, so this interface (and the guard test over the source) is what prevents
/// it. The draft is only created after the user approved it (<c>EmailDraftService</c>). Every
/// implementation reports <see cref="Mode"/> so the UI can label demo data.
/// </para>
/// </summary>
public interface IGmailClient
{
    /// <summary><c>fake</c> or <c>live</c> (see <see cref="GmailModes"/>).</summary>
    string Mode { get; }

    /// <summary>Lists the messages matching the query (metadata only, in Gmail's order).</summary>
    Task<GmailListResult> ListMessagesAsync(GmailListQuery query, CancellationToken cancellationToken);

    /// <summary>One message with its extracted plain text; null when Gmail has no such message.</summary>
    Task<GmailMessageDetail?> GetMessageAsync(string id, CancellationToken cancellationToken);

    /// <summary>One thread with its messages, oldest first; null when Gmail has no such thread.</summary>
    Task<GmailThread?> GetThreadAsync(string id, CancellationToken cancellationToken);

    /// <summary>The connected account's profile.</summary>
    Task<GmailProfile> GetProfileAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Creates a Gmail <b>draft</b> (<c>POST drafts</c> with <c>{"message":{"raw":..., "threadId":...}}</c>)
    /// and returns its Gmail draft id. It never sends: the draft stays in the user's Gmail until
    /// they send it themselves. A failure is a typed exception (never a success with a fake id).
    /// </summary>
    Task<string> CreateDraftAsync(
        string to,
        string subject,
        string body,
        string? threadId,
        string? inReplyToMessageIdHeader,
        CancellationToken cancellationToken);
}

/// <summary>
/// Gmail rejected the draft creation (non-2xx). <see cref="ErrorCode"/> is a short code such as
/// <c>gmail_500</c> or <c>gmail_401</c>, never a response body.
/// </summary>
public sealed class GmailDraftException : Exception
{
    public const string DefaultMessage = "Gmail did not confirm the draft.";

    public GmailDraftException(string errorCode, Exception? innerException = null)
        : base(DefaultMessage, innerException)
    {
        ErrorCode = errorCode;
    }

    /// <summary>A short, safe code (an HTTP status or a failure name).</summary>
    public string ErrorCode { get; }
}

/// <summary>One page of the Gmail list.</summary>
public sealed record GmailListResult(IReadOnlyList<GmailListItem> Items, string? NextPageToken);

/// <summary>
/// Gmail cannot serve the request right now (429 or 5xx, or unreachable). The API maps it to 503.
/// The message is safe to show: it never carries a response body or a URL.
/// </summary>
public sealed class GmailUnavailableException : Exception
{
    public const string DefaultMessage = "Gmail is unavailable right now. Try again in a moment.";

    public GmailUnavailableException(string message = DefaultMessage, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// The rules for Gmail message and thread ids, shared by the API and the clients: 1 to 64
/// characters of <c>[A-Za-z0-9]</c> (Gmail's ids are hex strings). Anything else is rejected before
/// it can reach a URL.
/// </summary>
public static partial class GmailIds
{
    public const int MaxLength = 64;

    public static bool IsValid(string? id) => id is not null && IdPattern().IsMatch(id);

    [GeneratedRegex("^[A-Za-z0-9]{1,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();
}
