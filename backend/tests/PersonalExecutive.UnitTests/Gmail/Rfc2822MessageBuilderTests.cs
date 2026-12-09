using System.Text;
using PersonalExecutive.Application.Gmail;

namespace PersonalExecutive.UnitTests.Gmail;

/// <summary>
/// The pure RFC 2822 draft builder: the headers Gmail needs, the RFC 2047 subject, In-Reply-To and
/// References, a base64 body, CRLF everywhere, the base64url raw form without padding and no From
/// header. Header injection is impossible.
/// </summary>
public sealed class Rfc2822MessageBuilderTests
{
    private static string[] Lines(string message) =>
        message.Split("\r\n", StringSplitOptions.None);

    [Fact]
    public void The_headers_are_the_ones_a_reply_draft_needs_and_there_is_no_from()
    {
        var message = Rfc2822MessageBuilder.Build(
            "jane.roe@example.com",
            "Re: Quarterly plan",
            "Thanks, I will look at it.",
            "<original@example.com>");

        var lines = Lines(message);
        Assert.Contains("To: jane.roe@example.com", lines);
        Assert.Contains("Subject: Re: Quarterly plan", lines);
        Assert.Contains("In-Reply-To: <original@example.com>", lines);
        Assert.Contains("References: <original@example.com>", lines);
        Assert.Contains("MIME-Version: 1.0", lines);
        Assert.Contains("Content-Type: text/plain; charset=utf-8", lines);
        Assert.Contains("Content-Transfer-Encoding: base64", lines);
        Assert.DoesNotContain(lines, line => line.StartsWith("From:", StringComparison.Ordinal));

        // Headers end with an empty line, then the body.
        var blank = Array.IndexOf(lines, string.Empty);
        Assert.True(blank > 0);
        Assert.Equal("Thanks, I will look at it.", Encoding.UTF8.GetString(Convert.FromBase64String(
            string.Concat(lines[(blank + 1)..]))));
    }

    [Fact]
    public void A_non_ascii_subject_is_rfc_2047_encoded()
    {
        var message = Rfc2822MessageBuilder.Build("jane@example.com", "Re: Grüße – Café", "body", null);

        var subject = Lines(message).Single(line => line.StartsWith("Subject: ", StringComparison.Ordinal))["Subject: ".Length..];
        Assert.StartsWith("=?UTF-8?B?", subject, StringComparison.Ordinal);
        Assert.EndsWith("?=", subject, StringComparison.Ordinal);

        var encoded = subject["=?UTF-8?B?".Length..^2];
        Assert.Equal("Re: Grüße – Café", Encoding.UTF8.GetString(Convert.FromBase64String(encoded)));

        // The header itself is pure ASCII on the wire.
        Assert.All(subject, character => Assert.True(character < 128));
    }

    [Fact]
    public void An_ascii_subject_is_left_alone()
    {
        Assert.Equal("Re: Hello", Rfc2822MessageBuilder.EncodeHeaderValue("Re: Hello"));
    }

    [Fact]
    public void The_body_is_base64_wrapped_at_76_characters_with_crlf()
    {
        var body = string.Join(' ', Enumerable.Repeat("word", 100));
        var message = Rfc2822MessageBuilder.Build("jane@example.com", "Subject", body, null);

        var lines = Lines(message);
        var blank = Array.IndexOf(lines, string.Empty);
        var bodyLines = lines[(blank + 1)..].Where(line => line.Length > 0).ToArray();

        Assert.True(bodyLines.Length > 1);
        Assert.All(bodyLines, line => Assert.True(line.Length <= Rfc2822MessageBuilder.MaxLineLength));
        Assert.Equal(body, Encoding.UTF8.GetString(Convert.FromBase64String(string.Concat(bodyLines))));
    }

    [Fact]
    public void Every_line_end_is_crlf_and_no_bare_lf_or_cr_remains()
    {
        var message = Rfc2822MessageBuilder.Build("jane@example.com", "Subject", "line one\nline two", "<id@example.com>");

        Assert.DoesNotContain("\n", message.Replace("\r\n", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.DoesNotContain("\r", message.Replace("\r\n", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Fact]
    public void The_raw_value_is_base64url_of_the_message_without_padding()
    {
        var message = Rfc2822MessageBuilder.Build("jane@example.com", "Subject", "body", null);
        var raw = Rfc2822MessageBuilder.BuildRaw("jane@example.com", "Subject", "body", null);

        Assert.DoesNotContain("=", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("+", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("/", raw, StringComparison.Ordinal);

        // Decoding (padding restored) gives exactly the built message.
        var normalized = raw.Replace('-', '+').Replace('_', '/');
        normalized += new string('=', (4 - (normalized.Length % 4)) % 4);
        Assert.Equal(message, Encoding.ASCII.GetString(Convert.FromBase64String(normalized)));
    }

    [Theory]
    [InlineData("jane@example.com\r\nBcc: attacker@example.com")]
    [InlineData("jane@example.com\nBcc: attacker@example.com")]
    public void A_line_break_in_a_header_is_rejected_not_stripped(string to)
    {
        Assert.Throws<ArgumentException>(() => Rfc2822MessageBuilder.Build(to, "Subject", "body", null));
    }

    [Fact]
    public void A_line_break_in_the_subject_or_the_message_id_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => Rfc2822MessageBuilder.Build("jane@example.com", "Subject\r\nBcc: x@example.com", "body", null));
        Assert.Throws<ArgumentException>(() => Rfc2822MessageBuilder.Build("jane@example.com", "Subject", "body", "<id@example.com>\nBcc: x@example.com"));
    }

    [Fact]
    public void Without_a_message_id_there_is_no_in_reply_to_or_references()
    {
        var lines = Lines(Rfc2822MessageBuilder.Build("jane@example.com", "Subject", "body", null));

        Assert.DoesNotContain(lines, line => line.StartsWith("In-Reply-To:", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, line => line.StartsWith("References:", StringComparison.Ordinal));
    }
}
