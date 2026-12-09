namespace PersonalExecutive.Application.Calendar;

/// <summary>
/// Day and week windows in the calendar's time zone (D-012), pure and unit tested.
/// <para>
/// A window runs from local midnight of its first day to local midnight after its last day. The
/// end is computed from the days themselves with <see cref="TimeZoneInfo"/>, never by adding 24
/// hours: on a DST change a day is 23 or 25 hours long.
/// </para>
/// </summary>
public static class CalendarWindows
{
    /// <summary>The window of one day.</summary>
    public static CalendarWindow Day(DateOnly day, TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(timeZone);

        return new CalendarWindow(day, day, Midnight(day, timeZone), Midnight(day.AddDays(1), timeZone));
    }

    /// <summary>
    /// The window of the week that starts on <paramref name="monday"/> (Monday to Sunday). A start
    /// that is not a Monday is the caller's error: the API validates it as a 400.
    /// </summary>
    public static CalendarWindow Week(DateOnly monday, TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(timeZone);

        if (monday.DayOfWeek != DayOfWeek.Monday)
        {
            throw new ArgumentException($"A week must start on a Monday, not on '{monday.DayOfWeek}'.", nameof(monday));
        }

        return new CalendarWindow(
            monday,
            monday.AddDays(6),
            Midnight(monday, timeZone),
            Midnight(monday.AddDays(7), timeZone));
    }

    /// <summary>The Monday of the week that contains <paramref name="day"/>.</summary>
    public static DateOnly MondayOf(DateOnly day)
    {
        var offset = ((int)day.DayOfWeek + 6) % 7;
        return day.AddDays(-offset);
    }

    /// <summary>
    /// Local midnight of a day as a <see cref="DateTimeOffset"/> in the zone. A day whose midnight
    /// does not exist (a DST jump at midnight, as in some zones) resolves to the first valid
    /// instant after it, which is what "the start of that day" means.
    /// </summary>
    public static DateTimeOffset Midnight(DateOnly day, TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(timeZone);

        var local = day.ToDateTime(TimeOnly.MinValue); // Kind = Unspecified: a local wall-clock time.
        var offset = timeZone.GetUtcOffset(local);

        if (timeZone.IsInvalidTime(local))
        {
            // The wall clock jumps over midnight: find the first valid instant after it.
            for (var minutes = 1; minutes <= 24 * 60; minutes++)
            {
                var candidate = local.AddMinutes(minutes);
                if (!timeZone.IsInvalidTime(candidate))
                {
                    local = candidate;
                    offset = timeZone.GetUtcOffset(candidate);
                    break;
                }
            }
        }

        // An extreme date (year 1 with a positive offset) has no representable instant: clamp
        // instead of throwing (the windows are data, never a programming error).
        var utcTicks = local.Ticks - offset.Ticks;
        if (utcTicks < DateTimeOffset.MinValue.UtcTicks)
        {
            return DateTimeOffset.MinValue;
        }

        if (utcTicks > DateTimeOffset.MaxValue.UtcTicks)
        {
            return DateTimeOffset.MaxValue;
        }

        return new DateTimeOffset(local, offset);
    }
}
