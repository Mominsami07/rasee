namespace PersonalExecutive.Domain.Gmail;

/// <summary>
/// One reply draft suggested by the AI and, only after the user approves it, created as a Gmail
/// draft (D-011). It is the email equivalent of an approval-gated assistant action, but it needs
/// no conversation.
/// <para>
/// <see cref="InReplyToMessageId"/> is the Gmail id of the message the draft answers;
/// <see cref="InReplyToMessageIdHeader"/> is its RFC 2822 <c>Message-ID</c> header, kept so the
/// Gmail call can set <c>In-Reply-To</c>/<c>References</c> without reading the message again.
/// <see cref="GmailDraftId"/> is only set when Gmail confirmed the draft; <see cref="ErrorCode"/>
/// is a short code, never a response body.
/// </para>
/// </summary>
public sealed class EmailDraft
{
    public Guid Id { get; set; }

    /// <summary>The Gmail thread of the original message.</summary>
    public string ThreadId { get; set; } = string.Empty;

    /// <summary>The Gmail id of the message this draft replies to.</summary>
    public string InReplyToMessageId { get; set; } = string.Empty;

    /// <summary>The <c>Message-ID</c> header of that message (for In-Reply-To/References), may be null.</summary>
    public string? InReplyToMessageIdHeader { get; set; }

    /// <summary>The recipient (one address).</summary>
    public string To { get; set; } = string.Empty;

    public string Subject { get; set; } = string.Empty;

    public string Body { get; set; } = string.Empty;

    public EmailDraftStatus Status { get; set; }

    /// <summary>The Gmail draft id, only after Gmail confirmed the creation.</summary>
    public string? GmailDraftId { get; set; }

    /// <summary>A short failure code (for example <c>gmail_500</c>), never a raw body.</summary>
    public string? ErrorCode { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }
}
