using PersonalExecutive.Infrastructure.Gmail;

namespace PersonalExecutive.UnitTests.Gmail;

public sealed class GmailPayloadMapperTests
{
    [Fact]
    public void The_html_escaped_snippet_from_gmail_is_decoded_to_plain_text()
    {
        // Synthetic message; Gmail escapes the snippet as HTML.
        const string json = """
            {"id":"m1","threadId":"t1","labelIds":["INBOX"],
             "snippet":"You&#39;re invited &amp; welcome &lt;b&gt;",
             "internalDate":"1765000000000",
             "payload":{"mimeType":"text/plain","headers":[{"name":"From","value":"Ada <ada@example.com>"},{"name":"Subject","value":"Hi"}],
                        "body":{"data":"SGVsbG8"}}}
            """;

        var message = GmailPayloadMapper.ParseMessage(json);

        // Decoded once: the text "<b>" is literal text for the UI (rendered by interpolation, never as HTML).
        Assert.Equal("You're invited & welcome <b>", message.Snippet);
    }
}
