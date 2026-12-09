namespace PersonalExecutive.Application.Google;

/// <summary>
/// The Google scopes this app requests, fixed in code (never configuration) so a deployment cannot
/// silently drop one. Source: <c>docs/GOOGLE_API.md</c>.
/// </summary>
public static class GoogleScopes
{
    public const string GmailReadonly = "https://www.googleapis.com/auth/gmail.readonly";

    /// <summary>
    /// <b>This scope also permits sending.</b> Google cannot prevent it, so the code is the guard:
    /// no send endpoint may exist (S3-03 adds the guard test).
    /// </summary>
    public const string GmailCompose = "https://www.googleapis.com/auth/gmail.compose";

    /// <summary>
    /// Calendar (Sprint 4, D-012): the narrowest scope accepted by both <c>events.list</c> and
    /// <c>events.insert</c>. It also permits changing and deleting events; the code never does
    /// either (guard test).
    /// </summary>
    public const string CalendarEventsOwned = "https://www.googleapis.com/auth/calendar.events.owned";

    /// <summary>The Gmail scopes: what the Gmail features need.</summary>
    public static IReadOnlyList<string> Gmail { get; } = [GmailReadonly, GmailCompose];

    /// <summary>The Calendar scopes: what the Calendar features need.</summary>
    public static IReadOnlyList<string> Calendar { get; } = [CalendarEventsOwned];

    /// <summary>Every scope requested at connect time (space-separated in the consent URL).</summary>
    public static IReadOnlyList<string> All { get; } = [GmailReadonly, GmailCompose, CalendarEventsOwned];

    /// <summary>True when a granted scope list satisfies every scope of one feature.</summary>
    public static bool Grants(IEnumerable<string> grantedScopes, IReadOnlyList<string> required)
    {
        ArgumentNullException.ThrowIfNull(grantedScopes);
        ArgumentNullException.ThrowIfNull(required);

        var granted = grantedScopes.ToHashSet(StringComparer.Ordinal);
        return required.All(granted.Contains);
    }
}
