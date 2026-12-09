namespace PersonalExecutive.Application.Google;

/// <summary>
/// The Google settings the Application layer needs, bound from <c>Google:*</c> in the API project.
/// <para>
/// <see cref="ClientId"/> is optional: without it the app runs in <b>fake mode</b> (the connection
/// endpoints say Google is not configured and the Gmail UI shows demo data), exactly like the
/// assistant without <c>Ai:ApiKey</c>. The endpoints are validated at startup (absolute https,
/// http only for a loopback fake server).
/// </para>
/// </summary>
public sealed class GoogleOptions
{
    public const string SectionName = "Google";

    public const string DefaultRedirectUri = "http://127.0.0.1:5080/api/google/oauth/callback";

    public const string DefaultAuthEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";

    public const string DefaultTokenEndpoint = "https://oauth2.googleapis.com/token";

    public const string DefaultRevokeEndpoint = "https://oauth2.googleapis.com/revoke";

    /// <summary>The Gmail REST base for the single user (docs/GOOGLE_API.md).</summary>
    public const string DefaultGmailBaseUrl = "https://gmail.googleapis.com/gmail/v1/users/me";

    /// <summary>The Calendar REST base (docs/GOOGLE_API.md, "Google Calendar API v3").</summary>
    public const string DefaultCalendarBaseUrl = "https://www.googleapis.com/calendar/v3";

    public const string DefaultFrontendBaseUrl = "http://localhost:5173";

    /// <summary>The OAuth client id. Only from user-secrets or the environment; empty means fake mode.</summary>
    public string? ClientId { get; set; }

    /// <summary>The OAuth client secret (optional for a desktop client, but kept when configured).</summary>
    public string? ClientSecret { get; set; }

    /// <summary>Loopback redirect handled by this API.</summary>
    public string RedirectUri { get; set; } = DefaultRedirectUri;

    public string AuthEndpoint { get; set; } = DefaultAuthEndpoint;

    public string TokenEndpoint { get; set; } = DefaultTokenEndpoint;

    public string RevokeEndpoint { get; set; } = DefaultRevokeEndpoint;

    /// <summary>
    /// The Gmail REST base (<c>.../gmail/v1/users/me</c>). Validated like the OAuth endpoints:
    /// absolute https, http only for a loopback fake Google server.
    /// </summary>
    public string GmailBaseUrl { get; set; } = DefaultGmailBaseUrl;

    /// <summary>
    /// The Calendar REST base (<c>.../calendar/v3</c>). Validated like the OAuth endpoints:
    /// absolute https, http only for a loopback fake Google server.
    /// </summary>
    public string CalendarBaseUrl { get; set; } = DefaultCalendarBaseUrl;

    /// <summary>Where the browser is sent back after the callback (the SPA settings page).</summary>
    public string FrontendBaseUrl { get; set; } = DefaultFrontendBaseUrl;

    /// <summary>Directory of the Data Protection key ring. Must be outside the repository.</summary>
    public string? KeyRingPath { get; set; }

    /// <summary>False without a client id: the app then reports itself as not configured.</summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(ClientId);

    /// <summary>
    /// The fixed scope list: Gmail (readonly plus compose, D-009) and Calendar
    /// (calendar.events.owned, D-012). It is code, not configuration, so a deployment cannot
    /// silently drop a scope the features need.
    /// </summary>
    public IReadOnlyList<string> Scopes => GoogleScopes.All;
}
