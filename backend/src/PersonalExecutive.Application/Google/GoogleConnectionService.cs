using System.Security.Cryptography;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Domain.Google;

namespace PersonalExecutive.Application.Google;

/// <summary>
/// The Google connection rules (D-009).
/// <para>
/// Start: a random state (32 bytes, base64url) and a PKCE verifier; the verifier is stored
/// encrypted with the state's 10-minute expiry, and the URL carries every parameter Google needs
/// (<c>access_type=offline</c>, <c>prompt=consent</c>, <c>include_granted_scopes=true</c>, S256).
/// </para>
/// <para>
/// Callback: the state is claimed atomically (single use) before the code is exchanged, so a
/// replayed callback never exchanges twice; a Google <c>error</c> or an invalid state stores
/// nothing. The tokens are encrypted before they reach the database and the granted scopes come
/// from the token response. Every outcome is audited.
/// </para>
/// <para>
/// Disconnect: revoke (best effort: a failure is recorded but the tokens are deleted anyway).
/// The access and refresh tokens, the code and the verifier are never logged.
/// </para>
/// </summary>
public sealed class GoogleConnectionService(
    IGoogleConnectionRepository connections,
    IOAuthStateRepository states,
    IGoogleTokenClient tokenClient,
    ITokenProtector protector,
    IAuditLog auditLog,
    GoogleOptions options,
    IClock clock) : IGoogleConnectionService
{
    /// <summary>How long a consent flow stays valid (docs/GOOGLE_API.md: 10 minutes).</summary>
    public static readonly TimeSpan StateLifetime = TimeSpan.FromMinutes(10);

    public const string AuditActor = "user";

    public const string AuditTarget = "google";

    public async Task<GoogleStartResponse> StartAsync(CancellationToken cancellationToken)
    {
        // Fail fast (409) before touching the database: fake mode has no work to do.
        EnsureConfigured();

        var now = clock.UtcNow;

        // Housekeeping: abandoned flows never matter again.
        await states.DeleteExpiredAsync(now - StateLifetime, cancellationToken);

        var codeVerifier = Pkce.CreateCodeVerifier();
        var state = new OAuthState
        {
            Id = Guid.NewGuid(),
            State = Pkce.Base64UrlEncode(RandomNumberGenerator.GetBytes(32)),
            EncryptedCodeVerifier = protector.Protect(codeVerifier),
            CreatedAtUtc = now,
            ExpiresAtUtc = now.Add(StateLifetime),
            Used = false,
        };

        await states.AddAsync(state, cancellationToken);
        await states.SaveChangesAsync(cancellationToken);

        return new GoogleStartResponse(BuildAuthorizationUrl(state.State, Pkce.CreateCodeChallenge(codeVerifier)));
    }

    /// <summary>
    /// The consent URL: exactly the documented parameters, in a stable order, all URL-encoded. The
    /// scopes are the fixed code list, space-separated.
    /// </summary>
    public string BuildAuthorizationUrl(string state, string codeChallenge)
    {
        EnsureConfigured();

        var parameters = new (string Name, string Value)[]
        {
            ("response_type", "code"),
            ("client_id", options.ClientId!),
            ("redirect_uri", options.RedirectUri),
            ("scope", string.Join(' ', GoogleScopes.All)),
            ("state", state),
            ("code_challenge", codeChallenge),
            ("code_challenge_method", Pkce.Method),
            ("access_type", "offline"),
            ("prompt", "consent"),
            ("include_granted_scopes", "true"),
        };

        var query = string.Join(
            '&',
            parameters.Select(parameter => $"{Uri.EscapeDataString(parameter.Name)}={Uri.EscapeDataString(parameter.Value)}"));

        return $"{options.AuthEndpoint}?{query}";
    }

    public async Task<GoogleCallbackResult> HandleCallbackAsync(
        string? code,
        string? state,
        string? error,
        CancellationToken cancellationToken)
    {
        EnsureConfigured();

        if (string.IsNullOrWhiteSpace(state))
        {
            await AuditAsync("oauth-callback", null, "rejected", """{"reason":"missing_state"}""", cancellationToken);
            return GoogleCallbackResult.InvalidState();
        }

        var now = clock.UtcNow;
        var pending = await states.FindAsync(state, cancellationToken);

        // A Google error (access_denied) is reported as denied, but only for a state we could have
        // issued; an unknown state is invalid_state whatever else is in the query.
        if (pending is null || pending.Used || pending.ExpiresAtUtc <= now)
        {
            await AuditAsync("oauth-callback", null, "rejected", """{"reason":"invalid_state"}""", cancellationToken);
            return GoogleCallbackResult.InvalidState();
        }

        if (!string.IsNullOrWhiteSpace(error))
        {
            // Still consume it: a denied flow is over.
            await states.TryMarkUsedAsync(state, now, cancellationToken);
            await AuditAsync("oauth-callback", null, "denied", $$"""{"error":"{{SanitizeCode(error)}}"}""", cancellationToken);
            return GoogleCallbackResult.Denied(SanitizeCode(error));
        }

        if (string.IsNullOrWhiteSpace(code))
        {
            await states.TryMarkUsedAsync(state, now, cancellationToken);
            await AuditAsync("oauth-callback", null, "failed", """{"reason":"missing_code"}""", cancellationToken);
            return GoogleCallbackResult.Error("missing_code");
        }

        // Claim the state BEFORE exchanging: the loser of a race (or a replay) stops here.
        if (!await states.TryMarkUsedAsync(state, now, cancellationToken))
        {
            await AuditAsync("oauth-callback", null, "rejected", """{"reason":"invalid_state"}""", cancellationToken);
            return GoogleCallbackResult.InvalidState();
        }

        GoogleTokenResponse tokens;
        try
        {
            tokens = await tokenClient.ExchangeCodeAsync(
                code,
                protector.Unprotect(pending.EncryptedCodeVerifier),
                options.RedirectUri,
                cancellationToken);
        }
        catch (GoogleTokenException exception)
        {
            await AuditAsync(
                "oauth-callback",
                null,
                "failed",
                $$"""{"error":"{{SanitizeCode(exception.ErrorCode)}}"}""",
                cancellationToken);
            return GoogleCallbackResult.Error(SanitizeCode(exception.ErrorCode) ?? "token_exchange_failed");
        }
        catch (TokenUnprotectException)
        {
            await AuditAsync("oauth-callback", null, "failed", """{"error":"unreadable_verifier"}""", cancellationToken);
            return GoogleCallbackResult.Error("stored_value_unreadable");
        }

        var connection = await connections.GetAsync(cancellationToken) ?? new GoogleConnection
        {
            Id = Guid.NewGuid(),
            ConnectedAtUtc = now,
        };

        connection.GrantedScopes = tokens.Scope ?? string.Join(' ', GoogleScopes.All);
        connection.EncryptedRefreshToken = tokens.RefreshToken is null
            ? connection.EncryptedRefreshToken
            : protector.Protect(tokens.RefreshToken);
        connection.EncryptedAccessToken = protector.Protect(tokens.AccessToken);
        connection.AccessTokenExpiresAtUtc = now.AddSeconds(tokens.ExpiresInSeconds);
        connection.Status = GoogleConnectionStatus.Connected;
        connection.LastErrorCode = null;
        connection.UpdatedAtUtc = now;

        await connections.SaveAsync(connection, cancellationToken);
        await connections.SaveChangesAsync(cancellationToken);

        await AuditAsync("oauth-callback", null, "connected", null, cancellationToken);
        return GoogleCallbackResult.Connected();
    }

    public async Task<GoogleStatusResponse> GetStatusAsync(CancellationToken cancellationToken)
    {
        if (!options.IsConfigured)
        {
            // Fake mode: the fake clients serve both features.
            return new GoogleStatusResponse(
                GoogleStatusValues.ModeFake,
                false,
                GoogleStatusValues.NotConnected,
                null,
                GoogleScopes.All,
                null,
                GoogleFeatureAvailability.All);
        }

        var connection = await connections.GetAsync(cancellationToken);
        if (connection is null)
        {
            return new GoogleStatusResponse(
                GoogleStatusValues.ModeLive,
                false,
                GoogleStatusValues.NotConnected,
                null,
                [],
                null,
                GoogleFeatureAvailability.None);
        }

        var reconnect = connection.Status == GoogleConnectionStatus.ReconnectNeeded;
        return new GoogleStatusResponse(
            GoogleStatusValues.ModeLive,
            connection.IsConnected,
            reconnect ? GoogleStatusValues.ReconnectNeeded : GoogleStatusValues.Connected,
            connection.AccountEmail,
            connection.Scopes,
            reconnect ? ReconnectReason(connection.LastErrorCode) : null,
            GoogleFeatureAvailability.FromGrantedScopes(connection.Scopes));
    }

    public async Task DisconnectAsync(CancellationToken cancellationToken)
    {
        EnsureConfigured();

        var connection = await connections.GetAsync(cancellationToken);
        if (connection is null)
        {
            await connections.DeleteAsync(cancellationToken);
            return;
        }

        var revoked = await TryRevokeAsync(connection, cancellationToken);

        await connections.DeleteAsync(cancellationToken);

        await AuditAsync(
            "disconnect",
            null,
            revoked ? "disconnected" : "disconnected_revoke_failed",
            null,
            cancellationToken);
    }

    /// <summary>Best effort: a revoke failure is recorded but never blocks the deletion.</summary>
    private async Task<bool> TryRevokeAsync(GoogleConnection connection, CancellationToken cancellationToken)
    {
        try
        {
            var refreshToken = protector.Unprotect(connection.EncryptedRefreshToken);
            return await tokenClient.RevokeAsync(refreshToken, cancellationToken);
        }
        catch (Exception exception) when (exception is GoogleTokenException or TokenUnprotectException or HttpRequestException)
        {
            return false;
        }
    }

    /// <summary>
    /// Plain-language reason for the status response. Only the stored code is used, never Google's
    /// text.
    /// </summary>
    public static string? ReconnectReason(string? lastErrorCode) => lastErrorCode switch
    {
        null => "Google requires a new connection.",
        "invalid_grant" => "Google no longer accepts the stored authorization: it expired (7 days in Testing mode) or was revoked.",
        _ => "Google requires a new connection.",
    };

    /// <summary>A short OAuth code only (letters, digits, underscore); anything else is dropped.</summary>
    public static string? SanitizeCode(string? code) =>
        string.IsNullOrWhiteSpace(code) || !code.All(character => char.IsAsciiLetterOrDigit(character) || character == '_')
            ? null
            : code;

    private void EnsureConfigured()
    {
        if (!options.IsConfigured)
        {
            throw new GoogleNotConfiguredException();
        }
    }

    private Task AuditAsync(
        string action,
        string? target,
        string outcome,
        string? details,
        CancellationToken cancellationToken) =>
        auditLog.RecordAsync(
            new AuditEntry(AuditActor, $"google.{action}", target ?? AuditTarget, outcome, details),
            cancellationToken);
}
