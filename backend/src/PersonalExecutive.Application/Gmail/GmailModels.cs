namespace PersonalExecutive.Application.Gmail;

// Read-only models of the Gmail module (D-009). They carry only what the app shows: no raw
// Gmail payload, no HTML and no attachment content ever leaves the client.

/// <summary>
/// What a client can say about its data: <see cref="Fake"/> means the app is not configured and
/// the UI must label the data "demo data"; <see cref="Live"/> means a real Gmail call.
/// </summary>
public static class GmailModes
{
    public const string Fake = "fake";

    public const string Live = "live";
}

/// <summary>The Gmail system labels this module understands (plus the ones it only classifies on).</summary>
public static class GmailLabels
{
    public const string Inbox = "INBOX";

    public const string Starred = "STARRED";

    public const string Important = "IMPORTANT";

    public const string Unread = "UNREAD";

    public const string Sent = "SENT";

    public const string Draft = "DRAFT";

    /// <summary>
    /// The labels a list request accepts (<c>GET /api/gmail/messages?label=</c>). Case-sensitive on
    /// purpose: these are Gmail's own names.
    /// </summary>
    public static IReadOnlyList<string> Filterable { get; } = [Inbox, Starred, Important, Unread, Sent, Draft];

    public static bool IsFilterable(string? label) =>
        label is not null && Filterable.Contains(label, StringComparer.Ordinal);
}

/// <summary>
/// One list request: an optional Gmail search text, one label (default INBOX), a page size and an
/// optional continuation token. Validated by <see cref="GmailQueryValidator"/>.
/// </summary>
public sealed record GmailListQuery(
    string? Query = null,
    string Label = GmailLabels.Inbox,
    int MaxResults = GmailListQuery.DefaultMaxResults,
    string? PageToken = null)
{
    public const int DefaultMaxResults = 25;

    public const int MinMaxResults = 1;

    public const int MaxMaxResults = 50;

    public const int QueryMaxLength = 500;

    public const int PageTokenMaxLength = 512;
}

/// <summary>A sender or recipient: the display name (may be empty) and the address.</summary>
public sealed record GmailAddress(string Name, string Address);

/// <summary>
/// The local importance of a message (no AI, no network): <c>high</c>, <c>normal</c> or
/// <c>low</c>, with short reason codes for every rule that fired (<c>starred</c>,
/// <c>important_label</c>, <c>promotions</c>, <c>unread</c>, ...).
/// </summary>
public sealed record GmailImportance(string Level, IReadOnlyList<string> Reasons);

/// <summary>The values of <see cref="GmailImportance.Level"/>.</summary>
public static class GmailImportanceLevels
{
    public const string High = "high";

    public const string Normal = "normal";

    public const string Low = "low";
}

/// <summary>An attachment's metadata only: it is never downloaded.</summary>
public sealed record GmailAttachment(string Filename, string MimeType, long Size);

/// <summary>One message in a list: metadata and headers only, no body.</summary>
public sealed record GmailListItem(
    string Id,
    string ThreadId,
    GmailAddress From,
    string Subject,
    DateTimeOffset Date,
    string Snippet,
    IReadOnlyList<string> Labels,
    bool Unread,
    GmailImportance Importance);

/// <summary>Where <see cref="GmailMessageDetail.BodyText"/> came from.</summary>
public static class GmailBodySources
{
    public const string Plain = "plain";

    public const string HtmlStripped = "html_stripped";

    public const string None = "none";
}

/// <summary>
/// One message, read: the list fields plus recipients, the extracted text and the attachment
/// metadata. <see cref="BodyText"/> is always plain text (HTML is stripped, never returned).
/// </summary>
public sealed record GmailMessageDetail(
    string Id,
    string ThreadId,
    GmailAddress From,
    IReadOnlyList<GmailAddress> To,
    IReadOnlyList<GmailAddress> Cc,
    string Subject,
    DateTimeOffset Date,
    string Snippet,
    IReadOnlyList<string> Labels,
    bool Unread,
    GmailImportance Importance,
    string BodyText,
    string BodySource,
    bool BodyTruncated,
    IReadOnlyList<GmailAttachment> Attachments,
    string? MessageIdHeader = null);

/// <summary>A thread: its messages, oldest first.</summary>
public sealed record GmailThread(string Id, IReadOnlyList<GmailMessageDetail> Messages);

/// <summary>The connected account (only the address is used).</summary>
public sealed record GmailProfile(string EmailAddress);

/// <summary><c>GET /api/gmail/messages</c>: the mode, the page and the cursor for the next page.</summary>
public sealed record GmailListResponse(string Mode, IReadOnlyList<GmailListItem> Items, string? NextPageToken);

/// <summary><c>GET /api/gmail/messages/{id}</c>: the mode and the message.</summary>
public sealed record GmailMessageResponse(string Mode, GmailMessageDetail Item);

/// <summary><c>GET /api/gmail/threads/{id}</c>: the mode and the thread.</summary>
public sealed record GmailThreadResponse(string Mode, GmailThread Item);
