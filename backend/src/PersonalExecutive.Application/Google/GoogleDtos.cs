namespace PersonalExecutive.Application.Google;

/// <summary>
/// <c>GET /api/google/status</c>: <c>mode</c> is <c>fake</c> (no client id: demo data) or
/// <c>live</c>; <c>status</c> is <c>connected</c>, <c>reconnectNeeded</c> or <c>notConnected</c>.
/// <c>reconnectReason</c> explains a reconnect in plain words (never a raw Google response).
/// <c>features</c> says which feature the stored granted scopes actually allow (D-012): a
/// Gmail-only connection keeps Gmail working and reports Calendar false.
/// </summary>
public sealed record GoogleStatusResponse(
    string Mode,
    bool Connected,
    string Status,
    string? AccountEmail,
    IReadOnlyList<string> Scopes,
    string? ReconnectReason,
    GoogleFeatureAvailability Features);

/// <summary>Which features the stored granted scopes allow (both true in fake mode).</summary>
public sealed record GoogleFeatureAvailability(bool Gmail, bool Calendar)
{
    public static GoogleFeatureAvailability All { get; } = new(Gmail: true, Calendar: true);

    public static GoogleFeatureAvailability None { get; } = new(Gmail: false, Calendar: false);

    /// <summary>What a granted scope list allows.</summary>
    public static GoogleFeatureAvailability FromGrantedScopes(IEnumerable<string> grantedScopes)
    {
        ArgumentNullException.ThrowIfNull(grantedScopes);

        var scopes = grantedScopes.ToArray();
        return new GoogleFeatureAvailability(
            GoogleScopes.Grants(scopes, GoogleScopes.Gmail),
            GoogleScopes.Grants(scopes, GoogleScopes.Calendar));
    }
}

/// <summary><c>POST /api/google/oauth/start</c>: the consent URL the browser must open.</summary>
public sealed record GoogleStartResponse(string AuthorizationUrl);

/// <summary>The values of <see cref="GoogleStatusResponse.Mode"/> and <see cref="GoogleStatusResponse.Status"/>.</summary>
public static class GoogleStatusValues
{
    public const string ModeFake = "fake";

    public const string ModeLive = "live";

    public const string Connected = "connected";

    public const string ReconnectNeeded = "reconnectNeeded";

    public const string NotConnected = "notConnected";
}

/// <summary>How an OAuth callback ended (the redirect the browser receives names it).</summary>
public enum GoogleCallbackOutcome
{
    /// <summary>Tokens were exchanged and stored.</summary>
    Connected,

    /// <summary>The user refused on the consent screen (Google's <c>error=access_denied</c>).</summary>
    Denied,

    /// <summary>The state was unknown, already used or expired: nothing was exchanged.</summary>
    InvalidState,

    /// <summary>A valid state, but the exchange failed (Google error, network, bad stored data).</summary>
    Error,
}

/// <summary>
/// The outcome of a callback. <see cref="Detail"/> is a safe, short text (an OAuth error code or our
/// own message), never the code, the state or a token.
/// </summary>
public sealed record GoogleCallbackResult(GoogleCallbackOutcome Outcome, string? Detail = null)
{
    public static GoogleCallbackResult Connected() => new(GoogleCallbackOutcome.Connected);

    public static GoogleCallbackResult Denied(string? error) => new(GoogleCallbackOutcome.Denied, error);

    public static GoogleCallbackResult InvalidState() => new(GoogleCallbackOutcome.InvalidState);

    public static GoogleCallbackResult Error(string detail) => new(GoogleCallbackOutcome.Error, detail);
}
