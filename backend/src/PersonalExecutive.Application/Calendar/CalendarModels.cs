namespace PersonalExecutive.Application.Calendar;

/// <summary>
/// One calendar event as this app shows it (D-012). It is a plain data record: the text fields
/// come from Google and are <b>untrusted</b>, so no consumer may treat them as instructions, and
/// <see cref="Description"/> is plain text (the HTML of the source was stripped on the way in).
/// <para>
/// An all-day event has <see cref="AllDay"/> true and a midnight-to-midnight interval; Google's end
/// date is exclusive and is kept as such. <see cref="Start"/> and <see cref="End"/> carry the
/// original offset of the event.
/// </para>
/// </summary>
public sealed record CalendarEvent(
    string Id,
    string Status,
    string? Summary,
    string? Description,
    string? Location,
    DateTimeOffset Start,
    DateTimeOffset End,
    bool AllDay,
    string Transparency,
    string? MyResponseStatus,
    bool OrganizerSelf,
    string? HtmlLink)
{
    /// <summary>Google's default status when the field is missing.</summary>
    public const string StatusConfirmed = "confirmed";

    /// <summary>Google's default transparency when the field is missing (busy).</summary>
    public const string TransparencyOpaque = "opaque";

    public const string TransparencyTransparent = "transparent";

    public const string ResponseDeclined = "declined";

    /// <summary>True when the event occupies the user's time (D-012).</summary>
    public bool IsBusy =>
        !string.Equals(Status, CalendarEventStatus.Cancelled, StringComparison.OrdinalIgnoreCase)
        && !string.Equals(Transparency, TransparencyTransparent, StringComparison.OrdinalIgnoreCase)
        && !string.Equals(MyResponseStatus, ResponseDeclined, StringComparison.OrdinalIgnoreCase)
        && !AllDay;

    /// <summary>True when the event is cancelled (it is hidden from the lists).</summary>
    public bool IsCancelled =>
        string.Equals(Status, CalendarEventStatus.Cancelled, StringComparison.OrdinalIgnoreCase);
}

/// <summary>The event status values this app knows (Google may send others; they are kept as text).</summary>
public static class CalendarEventStatus
{
    public const string Confirmed = "confirmed";

    public const string Tentative = "tentative";

    public const string Cancelled = "cancelled";
}

/// <summary>
/// One half-open time window <c>[From, To)</c> in the calendar's local days (from local midnight of
/// the first day to local midnight after the last day). <see cref="From"/> and <see cref="To"/>
/// are computed with <see cref="TimeZoneInfo"/>, so a DST day is 23 or 25 hours long.
/// </summary>
public sealed record CalendarWindow(
    DateOnly FirstDay,
    DateOnly LastDay,
    DateTimeOffset From,
    DateTimeOffset To)
{
    /// <summary>The window's duration (23, 24 or 25 hours for one day).</summary>
    public TimeSpan Duration => To - From;

    public bool Contains(DateOnly day) => day >= FirstDay && day <= LastDay;
}

/// <summary>Two busy events that share time, with the overlap interval.</summary>
public sealed record CalendarConflict(string FirstEventId, string SecondEventId, DateTimeOffset Start, DateTimeOffset End)
{
    /// <summary>The two ids, first in the order they were given.</summary>
    public IReadOnlyList<string> EventIds => [FirstEventId, SecondEventId];
}
