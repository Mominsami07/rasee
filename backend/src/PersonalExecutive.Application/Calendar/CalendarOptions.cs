namespace PersonalExecutive.Application.Calendar;

/// <summary>
/// The Calendar settings the Application layer needs, bound from <c>Calendar:*</c> in the API
/// project (D-012). <see cref="TimeZoneId"/> is an IANA id; empty means the machine's local zone.
/// </summary>
public sealed class CalendarOptions
{
    public const string SectionName = "Calendar";

    public const string TimeZoneKey = "Calendar:TimeZone";

    /// <summary>IANA time zone id of the calendar's day and week boundaries.</summary>
    public string? TimeZoneId { get; set; }

    /// <summary>The resolved zone (local when unset). Throws for an unknown id.</summary>
    public TimeZoneInfo ResolveTimeZone() => CalendarTimeZone.Resolve(TimeZoneId);

    /// <summary>The IANA id of the resolved zone (what the API reports as <c>timeZone</c>).</summary>
    public string ResolveIanaId() => CalendarTimeZone.IanaId(ResolveTimeZone());
}
