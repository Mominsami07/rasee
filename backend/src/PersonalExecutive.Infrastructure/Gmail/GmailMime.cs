namespace PersonalExecutive.Infrastructure.Gmail;

/// <summary>A MIME header (<c>name: value</c>), as Gmail returns it in <c>payload.headers</c>.</summary>
public sealed record MimeHeader(string Name, string Value)
{
    /// <summary>The value of the first header with this name (case-insensitive), or null.</summary>
    public static string? Find(IReadOnlyList<MimeHeader>? headers, string name) =>
        headers?.FirstOrDefault(header => string.Equals(header.Name, name, StringComparison.OrdinalIgnoreCase))?.Value;
}

/// <summary>One part's body (<c>payload.body</c>): the decoded size and the base64url data.</summary>
public sealed record MimeBody(long Size, string? Data, string? AttachmentId = null);

/// <summary>
/// One node of the MIME tree (<c>payload</c>), modelled on the documented MessagePart fields only
/// (docs/GOOGLE_API.md): <c>mimeType</c>, <c>filename</c>, <c>headers</c>, <c>body</c> and the
/// nested <c>parts</c>. A part with a filename is an attachment.
/// </summary>
public sealed record MimePart(
    string MimeType,
    string Filename,
    IReadOnlyList<MimeHeader> Headers,
    MimeBody Body,
    IReadOnlyList<MimePart> Parts)
{
    /// <summary>Gmail sets a filename only on attachments (and inline images).</summary>
    public bool IsAttachment => !string.IsNullOrEmpty(Filename);

    public string? ContentTypeHeader => MimeHeader.Find(Headers, "Content-Type");
}
