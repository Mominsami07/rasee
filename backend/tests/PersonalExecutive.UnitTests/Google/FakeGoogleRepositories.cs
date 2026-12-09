using PersonalExecutive.Application.Google;
using PersonalExecutive.Domain.Google;

namespace PersonalExecutive.UnitTests.Google;

/// <summary>In-memory <see cref="IGoogleConnectionRepository"/> (one row at most).</summary>
internal sealed class FakeGoogleConnectionRepository : IGoogleConnectionRepository
{
    public GoogleConnection? Item { get; set; }

    public int SaveCount { get; private set; }

    public int DeleteCount { get; private set; }

    public Task<GoogleConnection?> GetAsync(CancellationToken cancellationToken) => Task.FromResult(Item);

    public Task SaveAsync(GoogleConnection connection, CancellationToken cancellationToken)
    {
        Item = connection;
        SaveCount++;
        return Task.CompletedTask;
    }

    public Task<bool> DeleteAsync(CancellationToken cancellationToken)
    {
        var existed = Item is not null;
        Item = null;
        DeleteCount++;
        return Task.FromResult(existed);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>
/// In-memory <see cref="IOAuthStateRepository"/> with the same single-use rule as the SQL
/// implementation: only an existing, unused, unexpired state can be claimed once.
/// </summary>
internal sealed class FakeOAuthStateRepository : IOAuthStateRepository
{
    public List<OAuthState> Items { get; } = [];

    public Task AddAsync(OAuthState state, CancellationToken cancellationToken)
    {
        Items.Add(state);
        return Task.CompletedTask;
    }

    public Task<OAuthState?> FindAsync(string state, CancellationToken cancellationToken) =>
        Task.FromResult(Items.FirstOrDefault(item => item.State == state));

    public Task<bool> TryMarkUsedAsync(string state, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var item = Items.FirstOrDefault(candidate => candidate.State == state);
        if (item is null || item.Used || item.ExpiresAtUtc <= now)
        {
            return Task.FromResult(false);
        }

        item.Used = true;
        return Task.FromResult(true);
    }

    public Task<int> DeleteExpiredAsync(DateTimeOffset before, CancellationToken cancellationToken)
    {
        var removed = Items.RemoveAll(item => item.ExpiresAtUtc < before);
        return Task.FromResult(removed);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>
/// Scripted <see cref="IGoogleTokenClient"/>: answers with queued responses, records the calls (so a
/// test can prove one refresh) and can be made slow, so parallel callers really overlap.
/// </summary>
internal sealed class ScriptedTokenClient : IGoogleTokenClient
{
    private readonly Queue<Func<Task<GoogleTokenResponse>>> _script = new();

    public List<(string Kind, Dictionary<string, string>? Arguments)> Calls { get; } = [];

    public int RefreshCount => Calls.Count(call => call.Kind == "refresh");

    /// <summary>Awaitable gate: while set, every call waits for it (to force an overlap).</summary>
    public TaskCompletionSource? Gate { get; set; }

    public ScriptedTokenClient Respond(GoogleTokenResponse response)
    {
        _script.Enqueue(() => Task.FromResult(response));
        return this;
    }

    public ScriptedTokenClient Fail(GoogleTokenException exception)
    {
        _script.Enqueue(() => Task.FromException<GoogleTokenResponse>(exception));
        return this;
    }

    /// <summary>Queues a response computed when it is consumed (for "one refresh" checks).</summary>
    public ScriptedTokenClient RespondWith(Func<GoogleTokenResponse> factory)
    {
        _script.Enqueue(() => Task.FromResult(factory()));
        return this;
    }

    public async Task<GoogleTokenResponse> ExchangeCodeAsync(
        string code,
        string codeVerifier,
        string redirectUri,
        CancellationToken cancellationToken)
    {
        Calls.Add(("exchange", new Dictionary<string, string>
        {
            ["code"] = code,
            ["code_verifier"] = codeVerifier,
            ["redirect_uri"] = redirectUri,
        }));
        await WaitForGateAsync();
        return _script.Count == 0
            ? throw new InvalidOperationException("The scripted token client has no queued response.")
            : await _script.Dequeue()();
    }

    public async Task<GoogleTokenResponse> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
    {
        Calls.Add(("refresh", new Dictionary<string, string> { ["refresh_token"] = refreshToken }));
        await WaitForGateAsync();
        return _script.Count == 0
            ? throw new InvalidOperationException("The scripted token client has no queued response.")
            : await _script.Dequeue()();
    }

    public Task<bool> RevokeAsync(string token, CancellationToken cancellationToken)
    {
        Calls.Add(("revoke", new Dictionary<string, string> { ["token"] = token }));
        return Task.FromResult(RevokeSucceeds);
    }

    public bool RevokeSucceeds { get; set; } = true;

    private async Task WaitForGateAsync()
    {
        if (Gate is { } gate)
        {
            await gate.Task;
        }
    }
}
