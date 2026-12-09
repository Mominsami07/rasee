namespace PersonalExecutive.Application.Calendar;

/// <summary>
/// The stable problem-details codes of the Calendar module (D-012). The <c>type</c> of a problem is
/// <c>{TypePrefix}/{code}</c> and the code itself travels as <c>code</c> (and as the last segment of
/// <c>type</c>), so the UI can branch on one word without reading the detail text.
/// </summary>
public static class CalendarProblemCodes
{
    /// <summary>The base of every problem type URI (a made-up, non-dereferenceable host).</summary>
    public const string TypePrefix = "https://personal-executive.local/problems";

    /// <summary>The Calendar scope is missing from the stored grant: reconnect Google (409).</summary>
    public const string PermissionMissing = "calendar_permission_missing";

    /// <summary>Too many event pages: the window is refused instead of read forever (503).</summary>
    public const string TooManyPages = "calendar_too_many_pages";

    /// <summary>The type URI of one code.</summary>
    public static string TypeOf(string code) => $"{TypePrefix}/{code}";
}
