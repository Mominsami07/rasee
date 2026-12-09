using System.Net;
using System.Text;
using System.Text.Json;
using PersonalExecutive.Application.Gmail;
using PersonalExecutive.Application.Google;
using PersonalExecutive.Infrastructure.Gmail;
using PersonalExecutive.UnitTests.TestDoubles;

namespace PersonalExecutive.UnitTests.Gmail;

/// <summary>
/// <see cref="GmailClient.CreateDraftAsync"/> against a stub handler: the POST goes to
/// <c>.../drafts</c> with the Bearer token and the documented JSON body (a base64url raw RFC 2822
/// message and the thread id), a 401 refreshes once and retries, and a non-2xx is a typed failure
/// (never a fake success). No network.
/// </summary>
public sealed class GmailClientDraftTests
{
    private const string BaseUrl = "https://gmail.example.test/gmail/v1/users/me";

    private static GmailClient Create(GmailStubHandler handler, ScriptedTokenService tokens, TestLogger<GmailClient>? logger = null)
    {
        var http = new HttpClient(handler) { BaseAddress = new Uri(BaseUrl.TrimEnd('/') + "/") };
        return new GmailClient(http, tokens, logger ?? new TestLogger<GmailClient>());
    }

    [Fact]
    public async Task The_draft_post_uses_the_documented_path_body_and_bearer_token()
    {
        var handler = new GmailStubHandler()
            .Route("/drafts", HttpStatusCode.OK, """{"id":"r123456","message":{"id":"m9","threadId":"t1"}}""");
        var tokens = new ScriptedTokenService().Always("token-1");

        var draftId = await Create(handler, tokens).CreateDraftAsync(
            "jane.roe@example.com",
            "Re: Quarterly plan",
            "Thanks, I will look at it.",
            "t1",
            "<original@example.com>",
            CancellationToken.None);

        Assert.Equal("r123456", draftId);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.EndsWith("/drafts", request.Uri.AbsolutePath, StringComparison.Ordinal);
        Assert.Equal("Bearer token-1", request.Authorization);

        using var body = JsonDocument.Parse(request.Body!);
        var message = body.RootElement.GetProperty("message");
        Assert.Equal("t1", message.GetProperty("threadId").GetString());

        var raw = message.GetProperty("raw").GetString()!;
        Assert.DoesNotContain("=", raw, StringComparison.Ordinal);
        var normalized = raw.Replace('-', '+').Replace('_', '/');
        normalized += new string('=', (4 - (normalized.Length % 4)) % 4);
        var mime = Encoding.ASCII.GetString(Convert.FromBase64String(normalized));

        Assert.Contains("To: jane.roe@example.com\r\n", mime, StringComparison.Ordinal);
        Assert.Contains("In-Reply-To: <original@example.com>\r\n", mime, StringComparison.Ordinal);
        Assert.DoesNotContain("From:", mime, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_a_thread_id_the_body_has_no_thread_id()
    {
        var handler = new GmailStubHandler()
            .Route("/drafts", HttpStatusCode.OK, """{"id":"r1"}""");

        await Create(handler, new ScriptedTokenService().Always("t")).CreateDraftAsync(
            "jane@example.com",
            "Subject",
            "Body",
            threadId: null,
            inReplyToMessageIdHeader: null,
            CancellationToken.None);

        using var body = JsonDocument.Parse(Assert.Single(handler.Requests).Body!);
        Assert.False(body.RootElement.GetProperty("message").TryGetProperty("threadId", out _));
    }

    [Fact]
    public async Task A_401_refreshes_the_token_once_and_retries()
    {
        var handler = new GmailStubHandler();
        handler.Enqueue(HttpStatusCode.Unauthorized);
        handler.Enqueue(HttpStatusCode.OK, """{"id":"r1"}""");
        var tokens = new ScriptedTokenService().Token("stale").Token("fresh");

        var id = await Create(handler, tokens).CreateDraftAsync("jane@example.com", "S", "B", null, null, CancellationToken.None);

        Assert.Equal("r1", id);
        Assert.Equal(1, tokens.ForcedRefreshCount);
        Assert.Equal(["get", "force"], tokens.Calls);
        Assert.Equal("Bearer stale", handler.Requests[0].Authorization);
        Assert.Equal("Bearer fresh", handler.Requests[1].Authorization);
    }

    [Fact]
    public async Task A_401_twice_is_a_reconnect_exception()
    {
        var handler = new GmailStubHandler();
        handler.Enqueue(HttpStatusCode.Unauthorized);
        handler.Enqueue(HttpStatusCode.Unauthorized);
        var tokens = new ScriptedTokenService().Token("stale").Token("fresh");

        await Assert.ThrowsAsync<GoogleReconnectRequiredException>(() =>
            Create(handler, tokens).CreateDraftAsync("jane@example.com", "S", "B", null, null, CancellationToken.None));
    }

    [Fact]
    public async Task A_server_error_is_a_typed_failure_with_a_code_and_no_body()
    {
        var handler = new GmailStubHandler();
        handler.Enqueue(HttpStatusCode.InternalServerError, """{"error":{"message":"SECRET SERVER TEXT"}}""");

        var exception = await Assert.ThrowsAsync<GmailDraftException>(() =>
            Create(handler, new ScriptedTokenService().Token("t"))
                .CreateDraftAsync("jane@example.com", "S", "B", null, null, CancellationToken.None));

        Assert.Equal("gmail_500", exception.ErrorCode);
        Assert.DoesNotContain("SECRET SERVER TEXT", exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_2xx_without_a_draft_id_is_a_failure_not_a_success()
    {
        var handler = new GmailStubHandler();
        handler.Enqueue(HttpStatusCode.OK, "{}");

        var exception = await Assert.ThrowsAsync<GmailDraftException>(() =>
            Create(handler, new ScriptedTokenService().Token("t"))
                .CreateDraftAsync("jane@example.com", "S", "B", null, null, CancellationToken.None));

        Assert.Equal("gmail_unreadable_answer", exception.ErrorCode);
    }

    [Fact]
    public async Task The_logs_of_a_draft_creation_never_contain_the_subject_the_body_or_the_address()
    {
        var logger = new TestLogger<GmailClient>();
        var handler = new GmailStubHandler()
            .Route("/drafts", HttpStatusCode.OK, """{"id":"r1"}""");

        await Create(handler, new ScriptedTokenService().Always("secret-token"), logger).CreateDraftAsync(
            "secret.recipient@example.com",
            "SECRET SUBJECT",
            "SECRET BODY",
            "t1",
            null,
            CancellationToken.None);

        Assert.NotEmpty(logger.Messages);
        foreach (var message in logger.Messages)
        {
            Assert.DoesNotContain("SECRET SUBJECT", message, StringComparison.Ordinal);
            Assert.DoesNotContain("SECRET BODY", message, StringComparison.Ordinal);
            Assert.DoesNotContain("secret.recipient@example.com", message, StringComparison.Ordinal);
            Assert.DoesNotContain("secret-token", message, StringComparison.Ordinal);
        }
    }
}
