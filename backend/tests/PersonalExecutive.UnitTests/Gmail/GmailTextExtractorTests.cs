using System.Text;
using PersonalExecutive.Application.Gmail;
using PersonalExecutive.Infrastructure.Gmail;

namespace PersonalExecutive.UnitTests.Gmail;

/// <summary>
/// The text extraction of Gmail MIME trees: plain text is preferred, HTML is stripped (never
/// returned), attachments are listed and never decoded, base64url decodes with or without
/// padding, invalid data is <c>none</c> and the text is cut at 100,000 characters.
/// </summary>
public sealed class GmailTextExtractorTests
{
    private static MimeBody Encoded(string text, Encoding? encoding = null, bool padded = false)
    {
        var bytes = (encoding ?? Encoding.UTF8).GetBytes(text);
        var base64 = Convert.ToBase64String(bytes);
        var data = padded ? base64 : base64.TrimEnd('=');
        return new MimeBody(bytes.Length, data.Replace('+', '-').Replace('/', '_'));
    }

    internal static MimePart Part(
        string mimeType,
        string text,
        string filename = "",
        string? contentType = null,
        params MimePart[] children) =>
        new(
            mimeType,
            filename,
            contentType is null && text.Length == 0 && children.Length > 0
                ? []
                : [new MimeHeader("Content-Type", contentType ?? $"{mimeType}; charset=UTF-8")],
            text.Length == 0 && children.Length > 0 ? new MimeBody(0, null) : Encoded(text),
            children);

    private static MimePart Multipart(string mimeType, params MimePart[] children) =>
        new(mimeType, string.Empty, [], new MimeBody(0, null), children);

    [Fact]
    public void A_plain_text_part_is_returned_as_is()
    {
        var body = GmailTextExtractor.Extract(Part("text/plain", "Hello\r\n\r\nWorld  "));

        Assert.Equal(GmailBodySources.Plain, body.Source);
        Assert.Equal("Hello\n\nWorld", body.Text);
        Assert.False(body.Truncated);
    }

    [Fact]
    public void An_html_only_message_is_stripped_of_scripts_tags_and_entities_are_decoded()
    {
        const string html =
            "<html><head><title>T</title><style>p { color: red }</style></head><body>"
            + "<script>alert('x'); if (a < b) { }</script>"
            + "<p>Hello &amp; welcome&nbsp;friend</p><div>Line <b>two</b></div>"
            + "<ul><li>one</li><li>two</li></ul></body></html>";

        var body = GmailTextExtractor.Extract(Part("text/html", html));

        Assert.Equal(GmailBodySources.HtmlStripped, body.Source);
        Assert.DoesNotContain("alert", body.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("color: red", body.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("<", body.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(">", body.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("script", body.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Hello & welcome", body.Text, StringComparison.Ordinal);
        Assert.Contains("Line two", body.Text, StringComparison.Ordinal);
        Assert.Contains("one", body.Text, StringComparison.Ordinal);
        Assert.Contains("two", body.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Br_and_block_ends_become_newlines_and_blank_line_runs_are_collapsed()
    {
        var body = GmailTextExtractor.Extract(Part("text/html", "<p>a</p><br><br><br><div>b</div>"));

        Assert.Equal("a\n\nb", body.Text);
    }

    [Fact]
    public void Nested_multipart_picks_the_text_plain_part()
    {
        var root = Multipart(
            "multipart/mixed",
            Multipart(
                "multipart/alternative",
                Part("text/plain", "the plain version"),
                Part("text/html", "<p>the html version</p>")),
            Part("application/pdf", string.Empty, filename: "report.pdf", contentType: "application/pdf"));

        var body = GmailTextExtractor.Extract(root);

        Assert.Equal(GmailBodySources.Plain, body.Source);
        Assert.Equal("the plain version", body.Text);
    }

    [Fact]
    public void An_attachment_is_listed_with_metadata_and_never_decoded()
    {
        // The attachment carries decodable data: if it were decoded it would be the body.
        var attachment = new MimePart(
            "text/plain",
            "notes.txt",
            [new MimeHeader("Content-Type", "text/plain; charset=UTF-8")],
            Encoded("attachment content that must not become the body"),
            []);

        var root = Multipart("multipart/mixed", Part("text/html", "<p>body text</p>"), attachment);

        var body = GmailTextExtractor.Extract(root);
        var attachments = GmailTextExtractor.Attachments(root);

        Assert.Equal("body text", body.Text);
        Assert.DoesNotContain("attachment content", body.Text, StringComparison.Ordinal);

        var listed = Assert.Single(attachments);
        Assert.Equal("notes.txt", listed.Filename);
        Assert.Equal("text/plain", listed.MimeType);
        Assert.Equal(Encoding.UTF8.GetByteCount("attachment content that must not become the body"), listed.Size);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Base64url_decodes_with_and_without_padding(bool padded)
    {
        var part = new MimePart(
            "text/plain",
            string.Empty,
            [new MimeHeader("Content-Type", "text/plain; charset=UTF-8")],
            Encoded("a message with more than two bytes", padded: padded),
            []);

        Assert.Equal("a message with more than two bytes", GmailTextExtractor.Decode(part));
    }

    [Fact]
    public void Invalid_base64_gives_none_and_never_throws()
    {
        var part = new MimePart(
            "text/plain",
            string.Empty,
            [new MimeHeader("Content-Type", "text/plain; charset=UTF-8")],
            new MimeBody(10, "not*valid*base64!"),
            []);

        var body = GmailTextExtractor.Extract(part);

        Assert.Equal(GmailBodySources.None, body.Source);
        Assert.Equal(string.Empty, body.Text);
        Assert.Null(GmailTextExtractor.Decode(part));
    }

    [Fact]
    public void The_body_is_truncated_at_100000_characters()
    {
        var longText = new string('x', 100_000 + 500);

        var body = GmailTextExtractor.Extract(Part("text/plain", longText));

        Assert.True(body.Truncated);
        Assert.Equal(100_000, body.Text.Length);
    }

    [Fact]
    public void A_body_exactly_at_the_limit_is_not_marked_truncated()
    {
        var body = GmailTextExtractor.Extract(Part("text/plain", new string('y', 100_000)));

        Assert.False(body.Truncated);
        Assert.Equal(100_000, body.Text.Length);
    }

    [Fact]
    public void An_unknown_charset_falls_back_to_utf8()
    {
        var part = new MimePart(
            "text/plain",
            string.Empty,
            [new MimeHeader("Content-Type", "text/plain; charset=not-a-real-charset")],
            Encoded("fallback text"),
            []);

        Assert.Equal("fallback text", GmailTextExtractor.Decode(part));
    }

    [Fact]
    public void A_known_non_utf8_charset_is_used()
    {
        var latin1 = Encoding.Latin1;
        var part = new MimePart(
            "text/plain",
            string.Empty,
            [new MimeHeader("Content-Type", "text/plain; charset=\"iso-8859-1\"")],
            Encoded("café", latin1),
            []);

        Assert.Equal("café", GmailTextExtractor.Decode(part));
    }

    [Fact]
    public void A_message_without_a_decodable_body_is_none()
    {
        var empty = new MimePart("text/plain", string.Empty, [], new MimeBody(0, null), []);

        Assert.Equal(GmailBodySources.None, GmailTextExtractor.Extract(empty).Source);
        Assert.Equal(GmailBodySources.None, GmailTextExtractor.Extract(null).Source);
    }
}
