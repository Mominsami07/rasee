using System.Text;

namespace PersonalExecutive.Application.Gmail;

/// <summary>
/// Builds the RFC 2822 message of a Gmail draft (pure, unit tested). Headers: <c>To</c>, <c>Subject</c>
/// (RFC 2047 <c>=?UTF-8?B?...?=</c> when non-ASCII), <c>In-Reply-To</c>/<c>References</c> from the
/// original message's <c>Message-ID</c>, <c>MIME-Version</c>, <c>Content-Type: text/plain;
/// charset=utf-8</c> and <c>Content-Transfer-Encoding: base64</c>. CRLF line ends. <b>No From
/// header</b> (Gmail fills it in).
/// <para>
/// Header injection is impossible: a CR or LF in any header value is a validation error before
/// this builder runs, and the builder itself also rejects one (it never silently strips, which
/// could join two headers).
/// </para>
/// </summary>
public static class Rfc2822MessageBuilder
{
    /// <summary>Maximum length of one encoded line (RFC 2045: 76 characters plus CRLF).</summary>
    public const int MaxLineLength = 76;

    /// <summary>
    /// Builds the message. <paramref name="inReplyToMessageId"/> is the original <c>Message-ID</c>
    /// header (with its angle brackets, as Gmail returns it), or null for a draft that is not a reply.
    /// </summary>
    public static string Build(
        string to,
        string subject,
        string body,
        string? inReplyToMessageId,
        string? references = null)
    {
        ArgumentNullException.ThrowIfNull(to);
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentNullException.ThrowIfNull(body);

        EnsureNoHeaderInjection(EmailFieldNames.To, to);
        EnsureNoHeaderInjection(EmailFieldNames.Subject, subject);
        EnsureNoHeaderInjection("inReplyTo", inReplyToMessageId);
        EnsureNoHeaderInjection("references", references);

        var builder = new StringBuilder();
        AppendHeader(builder, "To", to);
        AppendHeader(builder, "Subject", EncodeHeaderValue(subject));

        if (!string.IsNullOrWhiteSpace(inReplyToMessageId))
        {
            AppendHeader(builder, "In-Reply-To", inReplyToMessageId.Trim());

            // References is the chain of the thread: the original id when nothing more is known.
            AppendHeader(builder, "References", string.IsNullOrWhiteSpace(references) ? inReplyToMessageId.Trim() : references.Trim());
        }

        AppendHeader(builder, "MIME-Version", "1.0");
        AppendHeader(builder, "Content-Type", "text/plain; charset=utf-8");
        AppendHeader(builder, "Content-Transfer-Encoding", "base64");

        // The empty line between headers and the body.
        builder.Append("\r\n");

        foreach (var line in Convert.ToBase64String(Encoding.UTF8.GetBytes(body)).Chunk(MaxLineLength))
        {
            builder.Append(new string(line)).Append("\r\n");
        }

        return builder.ToString();
    }

    /// <summary>The message as the base64url <c>raw</c> value Gmail expects (no padding).</summary>
    public static string BuildRaw(
        string to,
        string subject,
        string body,
        string? inReplyToMessageId,
        string? references = null) =>
        ToBase64Url(Encoding.ASCII.GetBytes(Build(to, subject, body, inReplyToMessageId, references)));

    /// <summary>base64url without padding (Gmail's <c>raw</c> format).</summary>
    public static string ToBase64Url(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);

        return Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    /// <summary>
    /// A header value as it must be on the wire: plain when it is ASCII, otherwise one RFC 2047
    /// encoded word (base64 UTF-8). A long encoded word is still one word (Gmail accepts it).
    /// </summary>
    public static string EncodeHeaderValue(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return value.All(character => character < 128)
            ? value
            : $"=?UTF-8?B?{Convert.ToBase64String(Encoding.UTF8.GetBytes(value))}?=";
    }

    private static void AppendHeader(StringBuilder builder, string name, string value) =>
        builder.Append(name).Append(": ").Append(value).Append("\r\n");

    private static void EnsureNoHeaderInjection(string name, string? value)
    {
        if (value is not null && EmailDraftValidators.HasLineBreak(value))
        {
            throw new ArgumentException($"The header '{name}' must not contain a line break.", nameof(value));
        }
    }
}
