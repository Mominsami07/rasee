namespace PersonalExecutive.Domain.Google;

/// <summary>
/// The Google OAuth connection of the single user: one row, replaced when the user connects again.
/// <para>
/// Tokens are stored <b>encrypted</b> (ASP.NET Core Data Protection, applied by Infrastructure);
/// the domain only carries the ciphertext. <see cref="AccountEmail"/> is null until a Gmail call
/// can read the profile (S3-02): the S3-01 scopes do not reveal it.
/// <see cref="LastErrorCode"/> is a short code such as <c>invalid_grant</c>, never a raw response
/// body.
/// </para>
/// </summary>
public sealed class GoogleConnection
{
    public Guid Id { get; set; }

    /// <summary>The Google account's address; null in S3-01 (unknown without extra scopes).</summary>
    public string? AccountEmail { get; set; }

    /// <summary>Space-separated scopes granted by the token response.</summary>
    public string GrantedScopes { get; set; } = string.Empty;

    /// <summary>Ciphertext of the refresh token (never the plain value).</summary>
    public string EncryptedRefreshToken { get; set; } = string.Empty;

    /// <summary>Ciphertext of the access token, or null when none is stored.</summary>
    public string? EncryptedAccessToken { get; set; }

    /// <summary>When the stored access token expires (UTC); <see cref="DateTimeOffset.MinValue"/> when unknown.</summary>
    public DateTimeOffset AccessTokenExpiresAtUtc { get; set; }

    public GoogleConnectionStatus Status { get; set; }

    public DateTimeOffset ConnectedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }

    /// <summary>A short error code (for example <c>invalid_grant</c>), never a response body.</summary>
    public string? LastErrorCode { get; set; }

    /// <summary>The granted scopes as a list (the stored value is space-separated).</summary>
    public IReadOnlyList<string> Scopes => GrantedScopes.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public bool IsConnected => Status == GoogleConnectionStatus.Connected;
}
