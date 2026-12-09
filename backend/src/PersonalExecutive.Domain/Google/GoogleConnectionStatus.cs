namespace PersonalExecutive.Domain.Google;

/// <summary>
/// State of the single stored Google connection. Stored as a string.
/// <para>
/// <see cref="ReconnectNeeded"/> is a normal, routine state, not an error: with a consent screen in
/// Testing the refresh token expires every 7 days (<c>docs/GOOGLE_API.md</c>). The stored metadata
/// stays; the user connects again.
/// </para>
/// </summary>
public enum GoogleConnectionStatus
{
    /// <summary>Tokens are stored and are believed to work.</summary>
    Connected,

    /// <summary>The refresh token was rejected (<c>invalid_grant</c>), revoked or expired: connect again.</summary>
    ReconnectNeeded,
}
