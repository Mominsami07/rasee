namespace PersonalExecutive.Application.Calendar;

/// <summary>
/// Resolves and names the calendar's time zone (<c>Calendar:TimeZone</c>, an IANA id such as
/// <c>Europe/Berlin</c>). Day and week windows are local midnights in that zone, so a DST day is
/// 23 or 25 hours long and must never be computed by adding 24 hours.
/// <para>
/// An empty setting means the machine's local zone, reported back as an IANA id when Windows only
/// knows the Windows id (<see cref="TimeZoneInfo.TryConvertWindowsIdToIanaId(string, out string)"/>).
/// A Windows installation may not carry the IANA database, so a configured IANA id is also mapped
/// to its Windows id before giving up.
/// </para>
/// </summary>
public static class CalendarTimeZone
{
    /// <summary>The configuration key named in error messages.</summary>
    public const string ConfigurationKey = "Calendar:TimeZone";

    /// <summary>Resolves the configured id (null/blank = the machine's local zone).</summary>
    public static TimeZoneInfo Resolve(string? ianaOrWindowsId)
    {
        if (string.IsNullOrWhiteSpace(ianaOrWindowsId))
        {
            return TimeZoneInfo.Local;
        }

        var id = ianaOrWindowsId.Trim();
        if (TimeZoneInfo.TryFindSystemTimeZoneById(id, out var timeZone))
        {
            return timeZone;
        }

        // Windows installations may not carry the IANA database but do have the mapping data.
        if (TimeZoneInfo.TryConvertIanaIdToWindowsId(id, out var windowsId)
            && TimeZoneInfo.TryFindSystemTimeZoneById(windowsId, out timeZone))
        {
            return timeZone;
        }

        throw new InvalidOperationException(
            $"Configuration '{ConfigurationKey}' is not a known time zone id ('{id}'). Use an IANA id such as 'Europe/Berlin'.");
    }

    /// <summary>
    /// The IANA id of a zone, for the API response: the zone's own id when it is already IANA,
    /// otherwise the mapped Windows id, otherwise the id itself (never a made-up value).
    /// </summary>
    public static string IanaId(TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(timeZone);

        if (timeZone.Id.Contains('/', StringComparison.Ordinal))
        {
            return timeZone.Id;
        }

        return TimeZoneInfo.TryConvertWindowsIdToIanaId(timeZone.Id, out var ianaId) ? ianaId : timeZone.Id;
    }
}
