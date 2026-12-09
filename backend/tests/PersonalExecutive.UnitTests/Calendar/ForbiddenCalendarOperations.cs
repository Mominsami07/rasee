namespace PersonalExecutive.UnitTests.Calendar;

/// <summary>
/// The single source of the Calendar operations this project must never call (D-012): the
/// <c>calendar.events.owned</c> scope permits changing and deleting events, so the code is the only
/// guard. The one allowed write is the POST that creates an event.
/// <para>
/// Matched case-insensitively anywhere in a C# file, except the word "import", which is too common
/// in C# (<c>using</c> statements, "import" in prose) to be a reliable signal: the guard test
/// checks <c>calendars/{id}/import</c> as the Calendar-specific form instead.
/// </para>
/// </summary>
internal static class ForbiddenCalendarOperations
{
    /// <summary>The forbidden Calendar REST paths or method names: change, delete, move, watch, ...</summary>
    public static IReadOnlyList<string> Paths { get; } =
    [
        "quickAdd",
        "calendarList",
        "/acl",
        "/watch",
        "/move",
        "/instances",
        "events/import",
    ];

    /// <summary>An HTTP method that changes or deletes an existing event.</summary>
    public static string MutationMethodPattern { get; } = @"HttpMethod\.(Put|Patch|Delete)";

    /// <summary>True when the text contains a forbidden path or method.</summary>
    public static bool ContainsForbiddenPath(string text) =>
        text is not null && Paths.Any(path => text.Contains(path, StringComparison.OrdinalIgnoreCase));

    /// <summary>True when the text sends an HTTP PUT, PATCH or DELETE (only relevant for Calendar code).</summary>
    public static bool ContainsMutationMethod(string text) =>
        text is not null && System.Text.RegularExpressions.Regex.IsMatch(
            text,
            MutationMethodPattern,
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// True when the text is Calendar code (so a PUT/PATCH/DELETE there would hit the calendar).
    /// "Calendar" is everywhere, so the marker is the API-specific text instead.
    /// </summary>
    public static bool MentionsCalendarCode(string text) =>
        text is not null
        && (text.Contains("calendars/primary", StringComparison.OrdinalIgnoreCase)
            || text.Contains("CalendarBaseUrl", StringComparison.Ordinal)
            || text.Contains("ICalendarClient", StringComparison.Ordinal));

    /// <summary>The first forbidden path found in a file's text, or null.</summary>
    public static string? FirstViolation(string text)
    {
        foreach (var path in Paths)
        {
            if (text.Contains(path, StringComparison.OrdinalIgnoreCase))
            {
                return path;
            }
        }

        return MentionsCalendarCode(text) && ContainsMutationMethod(text) ? MutationMethodPattern : null;
    }
}
