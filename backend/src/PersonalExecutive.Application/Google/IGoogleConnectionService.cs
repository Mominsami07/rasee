namespace PersonalExecutive.Application.Google;

/// <summary>
/// The shared Google connection (D-009), reused by Gmail (Sprint 3) and Calendar (Sprint 4):
/// start a consent flow, handle its callback, report the status and disconnect.
/// </summary>
public interface IGoogleConnectionService
{
    /// <summary>
    /// Creates a single-use state (10 min) with a PKCE verifier and returns the consent URL.
    /// Throws <see cref="GoogleNotConfiguredException"/> in fake mode (no client id).
    /// </summary>
    Task<GoogleStartResponse> StartAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Handles the redirect from Google: validates and consumes the state, exchanges the code and
    /// stores the encrypted tokens, or explains why nothing was stored.
    /// </summary>
    Task<GoogleCallbackResult> HandleCallbackAsync(
        string? code,
        string? state,
        string? error,
        CancellationToken cancellationToken);

    Task<GoogleStatusResponse> GetStatusAsync(CancellationToken cancellationToken);

    /// <summary>Revokes the refresh token (best effort) and deletes the stored connection.</summary>
    Task DisconnectAsync(CancellationToken cancellationToken);
}
