using System.Net;
using PersonalExecutive.Application.Google;
using PersonalExecutive.Infrastructure.Google;
using PersonalExecutive.UnitTests.Assistant;
using PersonalExecutive.UnitTests.TestDoubles;

namespace PersonalExecutive.UnitTests.Google;

/// <summary>
/// <see cref="GoogleTokenClient"/> over a stub <see cref="HttpMessageHandler"/> (no network): the
/// form-urlencoded request, the parsed response, the error mapping and the rule that no token, code,
/// verifier or client secret ever reaches the log.
/// </summary>
public sealed class GoogleTokenClientTests
{
    private const string AccessToken = "ya29.plain-access-token";
    private const string RefreshToken = "1//plain-refresh-token";
    private const string Code = "the-plain-auth-code";
    private const string Verifier = "the-plain-code-verifier";
    private const string ClientSecret = "the-plain-client-secret";

    private static GoogleOptions Options() => new()
    {
        ClientId = "test-client-id",
        ClientSecret = ClientSecret,
        TokenEndpoint = "https://oauth2.googleapis.com/token",
        RevokeEndpoint = "https://oauth2.googleapis.com/revoke",
    };

    private static (GoogleTokenClient Client, StubHttpMessageHandler Handler, TestLogger<GoogleTokenClient> Logger) Create()
    {
        var handler = new StubHttpMessageHandler();
        var logger = new TestLogger<GoogleTokenClient>();
        var client = new GoogleTokenClient(new HttpClient(handler), Options(), logger);
        return (client, handler, logger);
    }

    [Fact]
    public async Task The_code_exchange_posts_a_form_with_the_verifier_and_the_secret()
    {
        var (client, handler, _) = Create();
        handler.Enqueue(
            HttpStatusCode.OK,
            $$"""{"access_token":"{{AccessToken}}","expires_in":3600,"refresh_token":"{{RefreshToken}}","scope":"https://www.googleapis.com/auth/gmail.readonly","token_type":"Bearer"}""");

        var response = await client.ExchangeCodeAsync(Code, Verifier, "http://127.0.0.1:5080/api/google/oauth/callback", CancellationToken.None);

        Assert.Equal(AccessToken, response.AccessToken);
        Assert.Equal(RefreshToken, response.RefreshToken);
        Assert.Equal(3600, response.ExpiresInSeconds);
        Assert.Equal("https://www.googleapis.com/auth/gmail.readonly", response.Scope);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://oauth2.googleapis.com/token", request.Uri.ToString());
        var form = ParseForm(request.Body);
        Assert.Equal("authorization_code", form["grant_type"]);
        Assert.Equal(Code, form["code"]);
        Assert.Equal(Verifier, form["code_verifier"]);
        Assert.Equal(ClientSecret, form["client_secret"]);
        Assert.Equal("test-client-id", form["client_id"]);
        Assert.Equal("http://127.0.0.1:5080/api/google/oauth/callback", form["redirect_uri"]);
    }

    [Fact]
    public async Task The_refresh_posts_grant_type_refresh_token()
    {
        var (client, handler, _) = Create();
        handler.Enqueue(HttpStatusCode.OK, """{"access_token":"new-access","expires_in":1800}""");

        var response = await client.RefreshAsync(RefreshToken, CancellationToken.None);

        Assert.Equal("new-access", response.AccessToken);
        Assert.Null(response.RefreshToken);
        var form = ParseForm(Assert.Single(handler.Requests).Body);
        Assert.Equal("refresh_token", form["grant_type"]);
        Assert.Equal(RefreshToken, form["refresh_token"]);
    }

    [Fact]
    public async Task An_invalid_grant_error_is_mapped_to_the_short_code_only()
    {
        var (client, handler, _) = Create();
        handler.Enqueue(
            HttpStatusCode.BadRequest,
            """{"error":"invalid_grant","error_description":"Token has been expired or revoked: secret detail"}""");

        var exception = await Assert.ThrowsAsync<GoogleTokenException>(
            () => client.RefreshAsync(RefreshToken, CancellationToken.None));

        Assert.Equal("invalid_grant", exception.ErrorCode);
        Assert.True(exception.IsInvalidGrant);
        Assert.DoesNotContain("secret detail", exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unreachable_endpoint_is_a_typed_unavailable_failure()
    {
        var (client, handler, _) = Create();
        handler.EnqueueException(new HttpRequestException("connection refused"));

        var exception = await Assert.ThrowsAsync<GoogleTokenException>(
            () => client.RefreshAsync(RefreshToken, CancellationToken.None));

        Assert.Null(exception.ErrorCode);
    }

    [Fact]
    public async Task A_revoke_posts_the_token_and_reports_the_server_answer()
    {
        var (client, handler, _) = Create();
        handler.Enqueue(HttpStatusCode.OK, "");

        Assert.True(await client.RevokeAsync(RefreshToken, CancellationToken.None));

        var request = Assert.Single(handler.Requests);
        Assert.Equal("https://oauth2.googleapis.com/revoke", request.Uri.ToString());
        Assert.Equal(RefreshToken, ParseForm(request.Body)["token"]);
    }

    [Fact]
    public async Task Tokens_codes_the_verifier_and_the_secret_never_appear_in_the_log()
    {
        var (client, handler, logger) = Create();
        handler.Enqueue(
            HttpStatusCode.OK,
            $$"""{"access_token":"{{AccessToken}}","refresh_token":"{{RefreshToken}}","expires_in":3600}""");
        handler.Enqueue(
            HttpStatusCode.BadRequest,
            $$"""{"error":"invalid_grant","error_description":"{{RefreshToken}}"}""");

        await client.ExchangeCodeAsync(Code, Verifier, "http://127.0.0.1:5080/callback", CancellationToken.None);
        await Assert.ThrowsAsync<GoogleTokenException>(
            () => client.RefreshAsync(RefreshToken, CancellationToken.None));

        Assert.NotEmpty(logger.Messages);
        var log = string.Join('\n', logger.Messages);
        Assert.DoesNotContain(AccessToken, log, StringComparison.Ordinal);
        Assert.DoesNotContain(RefreshToken, log, StringComparison.Ordinal);
        Assert.DoesNotContain(Code, log, StringComparison.Ordinal);
        Assert.DoesNotContain(Verifier, log, StringComparison.Ordinal);
        Assert.DoesNotContain(ClientSecret, log, StringComparison.Ordinal);
    }

    /// <summary>application/x-www-form-urlencoded body as a dictionary.</summary>
    private static Dictionary<string, string> ParseForm(string body) =>
        body.Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair => pair.Split('=', 2))
            .ToDictionary(parts => Uri.UnescapeDataString(parts[0]), parts => parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : string.Empty);
}
