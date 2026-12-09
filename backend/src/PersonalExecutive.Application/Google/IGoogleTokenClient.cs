namespace PersonalExecutive.Application.Google;

/// <summary>The parsed JSON response of the token endpoint (only the documented fields).</summary>
public sealed record GoogleTokenResponse(
    string AccessToken,
    string? RefreshToken,
    string? Scope,
    string? TokenType,
    int ExpiresInSeconds);

/// <summary>
/// The token endpoint as a port (implemented over a typed HttpClient in Infrastructure). It never
/// logs a token, a code, a verifier or a response body.
/// </summary>
public interface IGoogleTokenClient
{
    /// <summary><c>grant_type=authorization_code</c> with the PKCE verifier.</summary>
    Task<GoogleTokenResponse> ExchangeCodeAsync(
        string code,
        string codeVerifier,
        string redirectUri,
        CancellationToken cancellationToken);

    /// <summary><c>grant_type=refresh_token</c>.</summary>
    Task<GoogleTokenResponse> RefreshAsync(string refreshToken, CancellationToken cancellationToken);

    /// <summary>Revokes a token (POST to the revoke endpoint). Returns false when the server refused.</summary>
    Task<bool> RevokeAsync(string token, CancellationToken cancellationToken);
}

/// <summary>
/// A failed token endpoint call. <see cref="ErrorCode"/> is the short OAuth code
/// (<c>invalid_grant</c>, <c>invalid_client</c>, ...) or null; the raw body is never exposed.
/// </summary>
public sealed class GoogleTokenException : Exception
{
    public GoogleTokenException(string? errorCode, string safeMessage, Exception? innerException = null)
        : base(safeMessage, innerException)
    {
        ErrorCode = errorCode;
    }

    /// <summary>The OAuth <c>error</c> code only, never the description or the body.</summary>
    public string? ErrorCode { get; }

    /// <summary>True when the refresh token is unusable and the user must connect again.</summary>
    public bool IsInvalidGrant => string.Equals(ErrorCode, "invalid_grant", StringComparison.Ordinal);

    public static GoogleTokenException InvalidGrant() =>
        new("invalid_grant", GoogleTokenMessages.ReconnectRequired);

    public static GoogleTokenException FromErrorCode(string? errorCode) =>
        new(errorCode, GoogleTokenMessages.ForErrorCode(errorCode));

    public static GoogleTokenException Unavailable() =>
        new(null, GoogleTokenMessages.Unavailable);
}

/// <summary>Safe, user-readable messages (never a token, code, verifier, secret or body).</summary>
public static class GoogleTokenMessages
{
    public const string ReconnectRequired =
        "Google no longer accepts the stored authorization (it expired or was revoked). Connect Google again.";

    public const string Unavailable = "The Google token service is unavailable. Try again in a moment.";

    public const string Rejected = "The Google token service rejected the request.";

    public static string ForErrorCode(string? errorCode) => errorCode switch
    {
        "invalid_grant" => ReconnectRequired,
        "invalid_client" => "Google rejected the OAuth client configuration. Check Google:ClientId and Google:ClientSecret.",
        "unauthorized_client" => "The OAuth client is not allowed to use this grant type.",
        "invalid_request" => Rejected,
        _ => Unavailable,
    };
}

/// <summary>Thrown when an access token is needed but the stored authorization is unusable (409, never 500).</summary>
public sealed class GoogleReconnectRequiredException : Exception
{
    public GoogleReconnectRequiredException(string? errorCode = "invalid_grant", Exception? innerException = null)
        : base(GoogleTokenMessages.ReconnectRequired, innerException)
    {
        ErrorCode = errorCode;
    }

    public string? ErrorCode { get; }
}
