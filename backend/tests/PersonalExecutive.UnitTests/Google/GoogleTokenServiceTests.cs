using PersonalExecutive.Application.Google;
using PersonalExecutive.Domain.Google;

namespace PersonalExecutive.UnitTests.Google;

/// <summary>
/// <see cref="GoogleTokenService"/> rules: a valid token is reused, a near-expiry one is refreshed,
/// <c>invalid_grant</c> marks the connection reconnect-needed (typed exception, never a 500), and
/// two parallel callers refresh exactly once.
/// </summary>
public sealed class GoogleTokenServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeGoogleConnectionRepository _connections = new();
    private readonly ScriptedTokenClient _tokenClient = new();
    private readonly TestClock _clock = new(Now);
    private readonly GoogleTokenRefreshCoordinator _coordinator = new();
    private readonly GoogleTokenService _service;

    public GoogleTokenServiceTests()
    {
        _service = new GoogleTokenService(
            _connections,
            _tokenClient,
            new FakeTokenProtector(),
            _coordinator,
            TestOptions.Configured(),
            _clock);
    }

    private GoogleConnection StoredConnection(DateTimeOffset accessExpiry, string access = "dp-protected:old-access") =>
        new()
        {
            Id = Guid.NewGuid(),
            EncryptedRefreshToken = "dp-protected:the-refresh-token",
            EncryptedAccessToken = access,
            AccessTokenExpiresAtUtc = accessExpiry,
            Status = GoogleConnectionStatus.Connected,
            ConnectedAtUtc = Now,
            UpdatedAtUtc = Now,
        };

    [Fact]
    public async Task A_valid_access_token_is_returned_without_a_refresh()
    {
        _connections.Item = StoredConnection(Now.AddMinutes(30));

        Assert.Equal("old-access", await _service.GetAccessTokenAsync(CancellationToken.None));
        Assert.Empty(_tokenClient.Calls);
    }

    [Fact]
    public async Task An_access_token_expiring_within_60_seconds_is_refreshed()
    {
        _connections.Item = StoredConnection(Now.AddSeconds(30));
        _tokenClient.Respond(new GoogleTokenResponse("new-access", null, null, "Bearer", 3600));

        Assert.Equal("new-access", await _service.GetAccessTokenAsync(CancellationToken.None));

        Assert.Equal(1, _tokenClient.RefreshCount);
        Assert.Equal("the-refresh-token", _tokenClient.Calls[0].Arguments!["refresh_token"]);
        Assert.Equal("dp-protected:new-access", _connections.Item!.EncryptedAccessToken);
        Assert.Equal(Now.AddSeconds(3600), _connections.Item.AccessTokenExpiresAtUtc);
    }

    [Fact]
    public async Task Invalid_grant_marks_reconnect_needed_keeps_the_row_and_throws_a_typed_exception()
    {
        var stored = StoredConnection(Now.AddSeconds(30));
        _connections.Item = stored;
        _tokenClient.Fail(GoogleTokenException.InvalidGrant());

        var exception = await Assert.ThrowsAsync<GoogleReconnectRequiredException>(
            () => _service.GetAccessTokenAsync(CancellationToken.None));

        Assert.Equal("invalid_grant", exception.ErrorCode);
        Assert.NotNull(_connections.Item);
        Assert.Equal(GoogleConnectionStatus.ReconnectNeeded, _connections.Item!.Status);
        Assert.Equal("invalid_grant", _connections.Item.LastErrorCode);
        Assert.Null(_connections.Item.EncryptedAccessToken);
        Assert.Equal("dp-protected:the-refresh-token", _connections.Item.EncryptedRefreshToken);

        // Once marked, the next call stops immediately with the same typed failure (still no 500).
        await Assert.ThrowsAsync<GoogleReconnectRequiredException>(
            () => _service.GetAccessTokenAsync(CancellationToken.None));
        Assert.Equal(1, _tokenClient.RefreshCount);
    }

    [Fact]
    public async Task A_temporary_token_failure_keeps_the_connection_and_propagates_the_typed_error()
    {
        _connections.Item = StoredConnection(Now.AddSeconds(30));
        _tokenClient.Fail(GoogleTokenException.Unavailable());

        await Assert.ThrowsAsync<GoogleTokenException>(() => _service.GetAccessTokenAsync(CancellationToken.None));

        Assert.Equal(GoogleConnectionStatus.Connected, _connections.Item!.Status);
    }

    [Fact]
    public async Task Nothing_connected_is_a_not_configured_failure()
    {
        await Assert.ThrowsAsync<GoogleNotConfiguredException>(
            () => _service.GetAccessTokenAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Fake_mode_is_a_not_configured_failure()
    {
        var service = new GoogleTokenService(
            _connections, _tokenClient, new FakeTokenProtector(), _coordinator, new GoogleOptions(), _clock);

        await Assert.ThrowsAsync<GoogleNotConfiguredException>(
            () => service.GetAccessTokenAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Parallel_callers_refresh_exactly_once()
    {
        _connections.Item = StoredConnection(Now.AddSeconds(30));

        // Both callers enter the service before the refresh completes: the gate holds the first
        // refresh open while the second caller waits on the coordinator's semaphore.
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _tokenClient.Gate = gate;
        _tokenClient.RespondWith(() => new GoogleTokenResponse("fresh-access", null, null, "Bearer", 3600));

        var first = _service.GetAccessTokenAsync(CancellationToken.None);
        var second = _service.GetAccessTokenAsync(CancellationToken.None);

        // Let both reach the semaphore, then release the refresh.
        await Task.Delay(50);
        gate.SetResult();

        var tokens = await Task.WhenAll(first, second);

        Assert.Equal(["fresh-access", "fresh-access"], tokens);
        Assert.Equal(1, _tokenClient.RefreshCount);
    }
}
