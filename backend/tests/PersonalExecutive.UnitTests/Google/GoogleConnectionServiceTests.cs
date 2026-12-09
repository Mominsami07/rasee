using System.Security.Cryptography;
using System.Text;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Google;
using PersonalExecutive.Domain.Google;
using PersonalExecutive.UnitTests.Assistant;

namespace PersonalExecutive.UnitTests.Google;

/// <summary>
/// <see cref="GoogleConnectionService"/> rules: the consent URL, the single-use state, the callback
/// outcomes (connected, denied, unknown/reused/expired state) and disconnect.
/// </summary>
public sealed class GoogleConnectionServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeGoogleConnectionRepository _connections = new();
    private readonly FakeOAuthStateRepository _states = new();
    private readonly ScriptedTokenClient _tokenClient = new();
    private readonly FakeAuditLog _audit = new();
    private readonly TestClock _clock = new(Now);
    private readonly GoogleOptions _options = TestOptions.Configured();
    private readonly GoogleConnectionService _service;

    public GoogleConnectionServiceTests()
    {
        _service = new GoogleConnectionService(
            _connections,
            _states,
            _tokenClient,
            new FakeTokenProtector(),
            _audit,
            _options,
            _clock);
    }

    [Fact]
    public async Task The_authorization_url_contains_every_required_parameter()
    {
        var started = await _service.StartAsync(CancellationToken.None);

        var query = ParseQuery(started.AuthorizationUrl);

        Assert.StartsWith("https://accounts.google.com/o/oauth2/v2/auth?", started.AuthorizationUrl, StringComparison.Ordinal);
        Assert.Equal("code", query["response_type"]);
        Assert.Equal("test-client-id.apps.googleusercontent.com", query["client_id"]);
        Assert.Equal("http://127.0.0.1:5080/api/google/oauth/callback", query["redirect_uri"]);
        Assert.Equal(
            "https://www.googleapis.com/auth/gmail.readonly https://www.googleapis.com/auth/gmail.compose https://www.googleapis.com/auth/calendar.events.owned",
            query["scope"]);
        Assert.False(string.IsNullOrWhiteSpace(query["state"]));
        Assert.False(string.IsNullOrWhiteSpace(query["code_challenge"]));
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.Equal("offline", query["access_type"]);
        Assert.Equal("consent", query["prompt"]);
        Assert.Equal("true", query["include_granted_scopes"]);
    }

    [Fact]
    public async Task The_S256_challenge_is_the_sha256_of_the_stored_verifier()
    {
        var started = await _service.StartAsync(CancellationToken.None);
        var query = ParseQuery(started.AuthorizationUrl);

        // The verifier is stored encrypted; the protector gives it back for the test to hash it.
        var storedVerifier = new FakeTokenProtector().Unprotect(Assert.Single(_states.Items).EncryptedCodeVerifier);
        var expected = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(storedVerifier)))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

        Assert.Equal(expected, query["code_challenge"]);
    }

    [Fact]
    public async Task The_state_is_random_and_has_at_least_32_bytes_of_entropy()
    {
        var first = ParseQuery((await _service.StartAsync(CancellationToken.None)).AuthorizationUrl)["state"];
        var second = ParseQuery((await _service.StartAsync(CancellationToken.None)).AuthorizationUrl)["state"];

        Assert.NotEqual(first, second);
        // 32 bytes base64url, unpadded: 43 characters.
        Assert.Equal(43, first.Length);
        Assert.DoesNotContain('=', first);
    }

    [Fact]
    public async Task The_state_expires_after_ten_minutes()
    {
        await _service.StartAsync(CancellationToken.None);

        var state = Assert.Single(_states.Items);
        Assert.Equal(Now.AddMinutes(10), state.ExpiresAtUtc);
        Assert.False(state.Used);
    }

    [Fact]
    public async Task The_callback_stores_encrypted_tokens_and_the_granted_scopes()
    {
        // The real Data Protection provider (ephemeral keys): the stored text must not contain the token.
        var protector = EphemeralProtection.CreateProtector();
        var service = new GoogleConnectionService(
            _connections, _states, _tokenClient, protector, _audit, _options, _clock);

        const string accessToken = "ya29.plain-access-token";
        const string refreshToken = "1//plain-refresh-token";
        var started = await service.StartAsync(CancellationToken.None);
        var state = ParseQuery(started.AuthorizationUrl)["state"];

        _tokenClient.Respond(new GoogleTokenResponse(
            accessToken, refreshToken, "https://www.googleapis.com/auth/gmail.readonly", "Bearer", 3600));

        var result = await service.HandleCallbackAsync("the-code", state, null, CancellationToken.None);

        Assert.Equal(GoogleCallbackOutcome.Connected, result.Outcome);
        var stored = Assert.IsType<GoogleConnection>(_connections.Item);
        Assert.Equal(GoogleConnectionStatus.Connected, stored.Status);
        Assert.Equal("https://www.googleapis.com/auth/gmail.readonly", stored.GrantedScopes);
        Assert.Null(stored.AccountEmail);
        Assert.NotNull(stored.EncryptedRefreshToken);
        Assert.DoesNotContain(refreshToken, stored.EncryptedRefreshToken, StringComparison.Ordinal);
        Assert.DoesNotContain(accessToken, stored.EncryptedAccessToken!, StringComparison.Ordinal);
        Assert.Equal(refreshToken, protector.Unprotect(stored.EncryptedRefreshToken));
        Assert.Equal(accessToken, protector.Unprotect(stored.EncryptedAccessToken!));
        Assert.Equal(Now.AddSeconds(3600), stored.AccessTokenExpiresAtUtc);
        Assert.Contains(_audit.Entries, entry => entry.Action == "google.oauth-callback" && entry.Outcome == "connected");
    }

    [Fact]
    public async Task The_callback_exchanges_the_code_with_the_stored_verifier()
    {
        var started = await _service.StartAsync(CancellationToken.None);
        var state = ParseQuery(started.AuthorizationUrl)["state"];
        var verifier = new FakeTokenProtector().Unprotect(Assert.Single(_states.Items).EncryptedCodeVerifier);
        _tokenClient.Respond(new GoogleTokenResponse("access", "refresh", null, "Bearer", 3600));

        await _service.HandleCallbackAsync("the-code", state, null, CancellationToken.None);

        var exchange = Assert.Single(_tokenClient.Calls);
        Assert.Equal("exchange", exchange.Kind);
        Assert.Equal("the-code", exchange.Arguments!["code"]);
        Assert.Equal(verifier, exchange.Arguments["code_verifier"]);
        Assert.Equal(_options.RedirectUri, exchange.Arguments["redirect_uri"]);
    }

    [Fact]
    public async Task A_denied_consent_stores_nothing()
    {
        var started = await _service.StartAsync(CancellationToken.None);
        var state = ParseQuery(started.AuthorizationUrl)["state"];

        var result = await _service.HandleCallbackAsync(null, state, "access_denied", CancellationToken.None);

        Assert.Equal(GoogleCallbackOutcome.Denied, result.Outcome);
        Assert.Null(_connections.Item);
        Assert.Empty(_tokenClient.Calls);
        Assert.True(Assert.Single(_states.Items).Used);
    }

    [Fact]
    public async Task An_unknown_state_is_rejected_without_a_token_call()
    {
        var result = await _service.HandleCallbackAsync("the-code", "not-a-state-we-issued", null, CancellationToken.None);

        Assert.Equal(GoogleCallbackOutcome.InvalidState, result.Outcome);
        Assert.Null(_connections.Item);
        Assert.Empty(_tokenClient.Calls);
    }

    [Fact]
    public async Task A_reused_state_is_rejected_and_exchanges_only_once()
    {
        var started = await _service.StartAsync(CancellationToken.None);
        var state = ParseQuery(started.AuthorizationUrl)["state"];
        _tokenClient.Respond(new GoogleTokenResponse("access", "refresh", null, "Bearer", 3600));

        var first = await _service.HandleCallbackAsync("the-code", state, null, CancellationToken.None);
        var second = await _service.HandleCallbackAsync("the-code", state, null, CancellationToken.None);

        Assert.Equal(GoogleCallbackOutcome.Connected, first.Outcome);
        Assert.Equal(GoogleCallbackOutcome.InvalidState, second.Outcome);
        Assert.Single(_tokenClient.Calls);
    }

    [Fact]
    public async Task An_expired_state_is_rejected()
    {
        var started = await _service.StartAsync(CancellationToken.None);
        var state = ParseQuery(started.AuthorizationUrl)["state"];
        _clock.Advance(TimeSpan.FromMinutes(11));

        var result = await _service.HandleCallbackAsync("the-code", state, null, CancellationToken.None);

        Assert.Equal(GoogleCallbackOutcome.InvalidState, result.Outcome);
        Assert.Null(_connections.Item);
        Assert.Empty(_tokenClient.Calls);
    }

    [Fact]
    public async Task A_missing_state_is_rejected()
    {
        var result = await _service.HandleCallbackAsync("the-code", null, null, CancellationToken.None);

        Assert.Equal(GoogleCallbackOutcome.InvalidState, result.Outcome);
    }

    [Fact]
    public async Task A_token_endpoint_error_stores_nothing_and_reports_the_code()
    {
        var started = await _service.StartAsync(CancellationToken.None);
        var state = ParseQuery(started.AuthorizationUrl)["state"];
        _tokenClient.Fail(GoogleTokenException.FromErrorCode("invalid_client"));

        var result = await _service.HandleCallbackAsync("the-code", state, null, CancellationToken.None);

        Assert.Equal(GoogleCallbackOutcome.Error, result.Outcome);
        Assert.Equal("invalid_client", result.Detail);
        Assert.Null(_connections.Item);
    }

    [Fact]
    public async Task In_fake_mode_start_is_a_typed_not_configured_failure_and_status_says_fake()
    {
        var service = new GoogleConnectionService(
            _connections, _states, _tokenClient, new FakeTokenProtector(), _audit, new GoogleOptions(), _clock);

        await Assert.ThrowsAsync<GoogleNotConfiguredException>(() => service.StartAsync(CancellationToken.None));

        var status = await service.GetStatusAsync(CancellationToken.None);
        Assert.Equal(GoogleStatusValues.ModeFake, status.Mode);
        Assert.False(status.Connected);
        Assert.Equal(GoogleStatusValues.NotConnected, status.Status);
    }

    [Fact]
    public async Task Status_reports_not_connected_then_connected_then_reconnect_needed_with_a_reason()
    {
        var notConnected = await _service.GetStatusAsync(CancellationToken.None);
        Assert.Equal(GoogleStatusValues.ModeLive, notConnected.Mode);
        Assert.Equal(GoogleStatusValues.NotConnected, notConnected.Status);
        Assert.False(notConnected.Connected);

        _connections.Item = new GoogleConnection
        {
            Id = Guid.NewGuid(),
            GrantedScopes = GoogleScopes.GmailReadonly,
            EncryptedRefreshToken = "dp-protected:refresh",
            Status = GoogleConnectionStatus.Connected,
            ConnectedAtUtc = Now,
            UpdatedAtUtc = Now,
        };
        var connected = await _service.GetStatusAsync(CancellationToken.None);
        Assert.True(connected.Connected);
        Assert.Equal([GoogleScopes.GmailReadonly], connected.Scopes);
        Assert.Null(connected.ReconnectReason);

        _connections.Item.Status = GoogleConnectionStatus.ReconnectNeeded;
        _connections.Item.LastErrorCode = "invalid_grant";
        var reconnect = await _service.GetStatusAsync(CancellationToken.None);
        Assert.False(reconnect.Connected);
        Assert.Equal(GoogleStatusValues.ReconnectNeeded, reconnect.Status);
        Assert.Contains("7 days", reconnect.ReconnectReason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Disconnect_revokes_the_refresh_token_and_deletes_the_connection()
    {
        _connections.Item = new GoogleConnection
        {
            Id = Guid.NewGuid(),
            EncryptedRefreshToken = "dp-protected:the-refresh-token",
            Status = GoogleConnectionStatus.Connected,
            ConnectedAtUtc = Now,
            UpdatedAtUtc = Now,
        };

        await _service.DisconnectAsync(CancellationToken.None);

        var revoke = Assert.Single(_tokenClient.Calls);
        Assert.Equal("revoke", revoke.Kind);
        Assert.Equal("the-refresh-token", revoke.Arguments!["token"]);
        Assert.Null(_connections.Item);
        Assert.Contains(_audit.Entries, entry => entry.Action == "google.disconnect" && entry.Outcome == "disconnected");
    }

    [Fact]
    public async Task Disconnect_still_deletes_when_revocation_fails()
    {
        _tokenClient.RevokeSucceeds = false;
        _connections.Item = new GoogleConnection
        {
            Id = Guid.NewGuid(),
            EncryptedRefreshToken = "dp-protected:the-refresh-token",
            Status = GoogleConnectionStatus.Connected,
            ConnectedAtUtc = Now,
            UpdatedAtUtc = Now,
        };

        await _service.DisconnectAsync(CancellationToken.None);

        Assert.Null(_connections.Item);
        Assert.Equal(1, _connections.DeleteCount);
        Assert.Contains(_audit.Entries, entry => entry.Outcome == "disconnected_revoke_failed");
    }

    /// <summary>The query string as a dictionary (the URL is the only place these values appear).</summary>
    internal static Dictionary<string, string> ParseQuery(string url)
    {
        var query = new Uri(url).Query.TrimStart('?');
        return query
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair => pair.Split('=', 2))
            .ToDictionary(
                parts => Uri.UnescapeDataString(parts[0]),
                parts => parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : string.Empty);
    }
}

/// <summary>Configured Google options for tests (a fake client, loopback endpoints).</summary>
internal static class TestOptions
{
    public static GoogleOptions Configured() => new()
    {
        ClientId = "test-client-id.apps.googleusercontent.com",
        ClientSecret = "test-client-secret",
        RedirectUri = "http://127.0.0.1:5080/api/google/oauth/callback",
        AuthEndpoint = "https://accounts.google.com/o/oauth2/v2/auth",
        TokenEndpoint = "https://oauth2.googleapis.com/token",
        RevokeEndpoint = "https://oauth2.googleapis.com/revoke",
        FrontendBaseUrl = "http://localhost:5173",
    };
}
