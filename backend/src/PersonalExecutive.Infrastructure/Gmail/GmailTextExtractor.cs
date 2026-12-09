using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using PersonalExecutive.Application.Gmail;

namespace PersonalExecutive.Infrastructure.Gmail;

/// <summary>What was extracted from a MIME tree: plain text only, and where it came from.</summary>
public sealed record ExtractedBody(string Text, string Source, bool Truncated)
{
    public static ExtractedBody None { get; } = new(string.Empty, GmailBodySources.None, false);
}

/// <summary>
/// Turns a Gmail MIME tree into plain text and attachment metadata (D-009: never render email
/// HTML). Pure functions, no network, no package.
/// <list type="bullet">
/// <item>It walks <c>parts</c> depth first and prefers the first non-attachment <c>text/plain</c>
/// part (a part with a filename is an attachment, never decoded).</item>
/// <item>Without one, the first non-attachment <c>text/html</c> part is stripped to text:
/// script/style/head with their content removed, br/p/div/li/tr ends become newlines, every other
/// tag is removed, entities are decoded and runs of blank lines and spaces collapsed.</item>
/// <item><c>body.data</c> is base64url (padding optional, per docs/GOOGLE_API.md): an invalid value
/// gives <c>none</c>, never an exception.</item>
/// <item>The charset comes from the part's Content-Type header and is used only when .NET supports
/// it (otherwise UTF-8).</item>
/// <item>The text is cut at 100,000 characters (marked truncated).</item>
/// </list>
/// Links and images are never followed or fetched.
/// </summary>
public static partial class GmailTextExtractor
{
    public const int MaxBodyLength = 100_000;

    public const string PlainMimeType = "text/plain";

    public const string HtmlMimeType = "text/html";

    /// <summary>Extracts the body text of one message.</summary>
    public static ExtractedBody Extract(MimePart? root)
    {
        if (root is null)
        {
            return ExtractedBody.None;
        }

        var parts = Flatten(root).Where(part => !part.IsAttachment && part.Body.Data is { Length: > 0 }).ToArray();

        var plain = parts.FirstOrDefault(part => IsMimeType(part.MimeType, PlainMimeType));
        if (plain is not null)
        {
            var decoded = Decode(plain);
            return decoded is null
                ? ExtractedBody.None
                : Limit(NormalizePlainText(decoded), GmailBodySources.Plain);
        }

        var html = parts.FirstOrDefault(part => IsMimeType(part.MimeType, HtmlMimeType));
        if (html is not null)
        {
            var decoded = Decode(html);
            return decoded is null
                ? ExtractedBody.None
                : Limit(HtmlToText(decoded), GmailBodySources.HtmlStripped);
        }

        return ExtractedBody.None;
    }

    /// <summary>Every attachment of the tree (metadata only: it is never downloaded or decoded).</summary>
    public static IReadOnlyList<GmailAttachment> Attachments(MimePart? root) =>
        root is null
            ? []
            : Flatten(root)
                .Where(part => part.IsAttachment)
                .Select(part => new GmailAttachment(part.Filename, part.MimeType, part.Body.Size))
                .ToArray();

    /// <summary>The tree in depth-first order, the root included.</summary>
    public static IEnumerable<MimePart> Flatten(MimePart root)
    {
        ArgumentNullException.ThrowIfNull(root);

        var stack = new Stack<MimePart>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var part = stack.Pop();
            yield return part;

            // Reversed so the children keep their original order in the depth-first walk.
            for (var index = part.Parts.Count - 1; index >= 0; index--)
            {
                stack.Push(part.Parts[index]);
            }
        }
    }

    public static bool IsMimeType(string? mimeType, string expected) =>
        string.Equals(mimeType, expected, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Decodes <c>body.data</c> as base64url, with or without padding (Gmail does not document
    /// it), using the part's charset. Null when the data is not valid base64url.
    /// </summary>
    public static string? Decode(MimePart part)
    {
        ArgumentNullException.ThrowIfNull(part);

        if (string.IsNullOrEmpty(part.Body.Data))
        {
            return null;
        }

        byte[] bytes;
        try
        {
            bytes = FromBase64Url(part.Body.Data);
        }
        catch (FormatException)
        {
            return null;
        }

        return CharsetOf(part.ContentTypeHeader).GetString(bytes);
    }

    /// <summary>Decodes base64url text, padding optional (standard base64 is accepted too).</summary>
    public static byte[] FromBase64Url(string data)
    {
        ArgumentNullException.ThrowIfNull(data);

        var normalized = data.Trim().Replace('-', '+').Replace('_', '/');
        normalized += (normalized.Length % 4) switch
        {
            2 => "==",
            3 => "=",
            0 => string.Empty,
            _ => throw new FormatException("Invalid base64 length."),
        };

        return Convert.FromBase64String(normalized);
    }

    /// <summary>Encodes base64url without padding (what a Gmail payload looks like).</summary>
    public static string ToBase64Url(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);

        return Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    /// <summary>
    /// The charset of a Content-Type header (<c>text/html; charset="iso-8859-1"</c>), or UTF-8. A
    /// charset .NET does not know (or a broken header) falls back to UTF-8 instead of throwing.
    /// </summary>
    public static Encoding CharsetOf(string? contentTypeHeader)
    {
        var charset = ReadCharset(contentTypeHeader);
        if (string.IsNullOrWhiteSpace(charset))
        {
            return Encoding.UTF8;
        }

        try
        {
            return Encoding.GetEncoding(charset.Trim().Trim('"'));
        }
        catch (ArgumentException)
        {
            return Encoding.UTF8;
        }
    }

    private static string? ReadCharset(string? contentTypeHeader)
    {
        if (string.IsNullOrWhiteSpace(contentTypeHeader))
        {
            return null;
        }

        var match = CharsetPattern().Match(contentTypeHeader);
        return match.Success ? match.Groups[1].Value : null;
    }

    [GeneratedRegex(@"charset\s*=\s*""?([^"";\s]+)""?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CharsetPattern();

    private static ExtractedBody Limit(string text, string source)
    {
        if (text.Length <= MaxBodyLength)
        {
            return new ExtractedBody(text, source, false);
        }

        return new ExtractedBody(text[..MaxBodyLength], source, true);
    }

    /// <summary>Plain text is kept as is, except for line endings and trailing whitespace.</summary>
    public static string NormalizePlainText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        return text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').TrimEnd();
    }

    /// <summary>
    /// HTML stripped to readable text: the content of script, style and head is dropped entirely,
    /// block-level ends become newlines, all other tags disappear, entities are decoded and
    /// whitespace runs are collapsed.
    /// </summary>
    public static string HtmlToText(string html)
    {
        ArgumentNullException.ThrowIfNull(html);

        var text = html;

        // Elements whose content is never text (they would otherwise leak script code or styles).
        text = DroppedElement().Replace(text, " ");

        // Comments.
        text = HtmlComment().Replace(text, " ");

        // A line break for every block boundary; <br> is a break, the others are paragraphs.
        text = BreakTag().Replace(text, "\n");
        text = BlockTag().Replace(text, "\n");

        // Every remaining tag is removed (never rendered).
        text = AnyTag().Replace(text, " ");

        text = WebUtility.HtmlDecode(text);

        // Collapse: spaces/tabs inside a line, then runs of blank lines.
        text = HorizontalSpace().Replace(text, " ");
        text = SpaceAroundNewline().Replace(text, "\n");
        text = BlankLines().Replace(text, "\n\n");

        return text.Trim();
    }

    [GeneratedRegex(@"<(script|style|head)\b[^>]*>.*?</\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex DroppedElement();

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex HtmlComment();

    [GeneratedRegex(@"<br\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BreakTag();

    [GeneratedRegex(@"</?(p|div|li|tr|ul|ol|table|h[1-6]|blockquote)\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BlockTag();

    [GeneratedRegex(@"<[^>]*>", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex AnyTag();

    [GeneratedRegex(@"[ \t\f\v]+", RegexOptions.CultureInvariant)]
    private static partial Regex HorizontalSpace();

    [GeneratedRegex(@"[ \t]*\n[ \t]*", RegexOptions.CultureInvariant)]
    private static partial Regex SpaceAroundNewline();

    [GeneratedRegex(@"\n{3,}", RegexOptions.CultureInvariant)]
    private static partial Regex BlankLines();
}
