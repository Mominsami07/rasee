using PersonalExecutive.Application.Common;
using PersonalExecutive.Domain.Google;

namespace PersonalExecutive.Application.Google;

/// <summary>Something is wrong: Google is not configured (409) or the connection must be renewed (409).</summary>
public sealed class GoogleNotConfiguredException : Exception
{
    public const string FakeModeMessage = "Google is not configured; the app is using demo data.";

    public GoogleNotConfiguredException(string message = FakeModeMessage)
        : base(message)
    {
    }
}

/// <summary>
/// Access tokens for Google calls (Gmail in S3-02, Calendar in Sprint 4). A stored access token is
/// returned while it is valid; one that expires within 60 s is refreshed with the refresh token.
/// </summary>
public interface IGoogleTokenService
{
    /// <summary>
    /// A valid access token, refreshed when needed.
    /// <para>
    /// Throws <see cref="GoogleReconnectRequiredException"/> (mapped to 409) when Google rejects the
    /// refresh token: the connection is then marked reconnect-needed and kept. Throws
    /// <see cref="GoogleNotConfiguredException"/> in fake mode, when nothing is connected, and
    /// <see cref="GoogleTokenException"/> for a temporary token endpoint failure.
    /// </para>
    /// </summary>
    Task<string> GetAccessTokenAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Like <see cref="GetAccessTokenAsync"/>, but never returns the stored access token: it always
    /// goes through a refresh. Used after a 401 from Google (the token was rejected although it had
    /// not expired yet) and after a refresh that returned a token Google rejected again.
    /// The reconnect exception is the same.
    /// </summary>
    Task<string> ForceRefreshAccessTokenAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Serializes token refreshes for the whole process. Registered as a singleton (it holds only a
/// semaphore, never a scoped service), so two parallel callers cannot both refresh: the first one
/// refreshes, the second waits, then reads the new token from the database.
/// </summary>
public sealed class GoogleTokenRefreshCoordinator : IDisposable
{
    private readonly SemaphoreSlim _semaphore = new(1, 1);

    public async Task<IDisposable> AcquireAsync(CancellationToken cancellationToken)
    {
        await _semaphore.WaitAsync(cancellationToken);
        return new Releaser(_semaphore);
    }

    public void Dispose() => _semaphore.Dispose();

    private sealed class Releaser(SemaphoreSlim semaphore) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                semaphore.Release();
            }
        }
    }
}

/// <summary>
/// Refreshes the stored tokens when the access token is missing or expires within 60 s.
/// <para>
/// Re-reads the connection after taking the coordinator's semaphore, so a waiting caller sees the
/// token the first caller just stored instead of refreshing again. An <c>invalid_grant</c> marks
/// the connection <see cref="GoogleConnectionStatus.ReconnectNeeded"/> (the row and its metadata are
/// kept) and throws <see cref="GoogleReconnectRequiredException"/>; it is never a 500.
/// </para>
/// </summary>
public sealed class GoogleTokenService(
    IGoogleConnectionRepository connections,
    IGoogleTokenClient tokenClient,
    ITokenProtector protector,
    GoogleTokenRefreshCoordinator coordinator,
    GoogleOptions options,
    IClock clock) : IGoogleTokenService
{
    /// <summary>Refresh this long before the real expiry.</summary>
    public static readonly TimeSpan ExpiryMargin = TimeSpan.FromSeconds(60);

    public async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        if (!options.IsConfigured)
        {
            throw new GoogleNotConfiguredException();
        }

        var connection = await connections.GetAsync(cancellationToken)
            ?? throw new GoogleNotConfiguredException("Google is not connected. Connect it first.");

        if (connection.Status == GoogleConnectionStatus.ReconnectNeeded)
        {
            throw new GoogleReconnectRequiredException(connection.LastErrorCode);
        }

        var accessToken = TryReadAccessToken(connection, clock.UtcNow);
        if (accessToken is not null)
        {
            return accessToken;
        }

        using (await coordinator.AcquireAsync(cancellationToken))
        {
            // Another caller may have refreshed while this one waited for the semaphore.
            connection = await connections.GetAsync(cancellationToken)
                ?? throw new GoogleNotConfiguredException("Google is not connected. Connect it first.");

            accessToken = TryReadAccessToken(connection, clock.UtcNow);
            if (accessToken is not null)
            {
                return accessToken;
            }

            return await RefreshAsync(connection, cancellationToken);
        }
    }

    public async Task<string> ForceRefreshAccessTokenAsync(CancellationToken cancellationToken)
    {
        if (!options.IsConfigured)
        {
            throw new GoogleNotConfiguredException();
        }

        var connection = await connections.GetAsync(cancellationToken)
            ?? throw new GoogleNotConfiguredException("Google is not connected. Connect it first.");

        if (connection.Status == GoogleConnectionStatus.ReconnectNeeded)
        {
            throw new GoogleReconnectRequiredException(connection.LastErrorCode);
        }

        using (await coordinator.AcquireAsync(cancellationToken))
        {
            // Re-read under the semaphore: another caller may just have stored a fresh token, but a
            // forced refresh still refreshes (the caller knows the token was rejected).
            connection = await connections.GetAsync(cancellationToken)
                ?? throw new GoogleNotConfiguredException("Google is not connected. Connect it first.");

            if (connection.Status == GoogleConnectionStatus.ReconnectNeeded)
            {
                throw new GoogleReconnectRequiredException(connection.LastErrorCode);
            }

            return await RefreshAsync(connection, cancellationToken);
        }
    }

    private string? TryReadAccessToken(GoogleConnection connection, DateTimeOffset now) =>
        !string.IsNullOrEmpty(connection.EncryptedAccessToken)
        && connection.AccessTokenExpiresAtUtc - now > ExpiryMargin
            ? protector.Unprotect(connection.EncryptedAccessToken)
            : null;

    private async Task<string> RefreshAsync(GoogleConnection connection, CancellationToken cancellationToken)
    {
        GoogleTokenResponse response;
        try
        {
            response = await tokenClient.RefreshAsync(
                protector.Unprotect(connection.EncryptedRefreshToken),
                cancellationToken);
        }
        catch (GoogleTokenException exception) when (exception.IsInvalidGrant)
        {
            connection.Status = GoogleConnectionStatus.ReconnectNeeded;
            connection.LastErrorCode = exception.ErrorCode;
            connection.EncryptedAccessToken = null;
            connection.UpdatedAtUtc = clock.UtcNow;
            await connections.SaveAsync(connection, cancellationToken);
            await connections.SaveChangesAsync(cancellationToken);

            throw new GoogleReconnectRequiredException(exception.ErrorCode, exception);
        }

        connection.EncryptedAccessToken = protector.Protect(response.AccessToken);
        connection.AccessTokenExpiresAtUtc = clock.UtcNow.AddSeconds(response.ExpiresInSeconds);
        connection.UpdatedAtUtc = clock.UtcNow;
        if (response.RefreshToken is not null)
        {
            connection.EncryptedRefreshToken = protector.Protect(response.RefreshToken);
        }

        await connections.SaveAsync(connection, cancellationToken);
        await connections.SaveChangesAsync(cancellationToken);

        return response.AccessToken;
    }
}
