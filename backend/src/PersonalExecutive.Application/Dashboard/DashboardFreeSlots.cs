using PersonalExecutive.Application.Calendar;

namespace PersonalExecutive.Application.Dashboard;

/// <summary>
/// The free slots of a working day (D-014), pure and unit tested: the gaps between the merged
/// busy intervals inside <c>[WorkdayStart, WorkdayEnd)</c> that last at least
/// <see cref="DashboardOptions.MinimumSlot"/> (15 minutes).
/// <para>
/// The busy intervals come from <see cref="CalendarBusyIntervals.Merge"/> (the same rule as
/// <c>get_busy_times</c>: a cancelled, transparent, declined or all-day event is not busy and
/// overlapping or touching intervals are merged), so a busy block that starts before the workday
/// or ends after it is clipped to it.
/// </para>
/// <para>
/// The start depends on the date: for <b>today</b> the slots begin at "now" rounded <b>up</b> to
/// the next quarter hour (at 15:07 nothing before 15:15 is offered), for a <b>future</b> date at
/// the workday start, and a <b>past</b> date has no free slots at all (it cannot be planned any
/// more).
/// </para>
/// </summary>
public static class DashboardFreeSlots
{
    /// <summary>The local wall-clock instant of a date and time in the zone.</summary>
    public static DateTimeOffset At(DateOnly day, TimeOnly time, TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(timeZone);

        var local = day.ToDateTime(time);
        var offset = timeZone.GetUtcOffset(local);

        // A wall-clock time that a DST jump skipped: use the offset in effect just after it.
        if (timeZone.IsInvalidTime(local))
        {
            offset = timeZone.GetUtcOffset(local.AddHours(1));
        }

        return new DateTimeOffset(local, offset);
    }

    /// <summary>"Now" rounded up to the next quarter hour (in the zone's wall clock).</summary>
    public static DateTimeOffset RoundUpToQuarterHour(DateTimeOffset now, TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(timeZone);

        var local = TimeZoneInfo.ConvertTime(now, timeZone).DateTime;
        var roundedUp = local.Second == 0 && local.Millisecond == 0 && local.Minute % 15 == 0
            ? local
            : local.AddMinutes(15 - (local.Minute % 15)).AddSeconds(-local.Second).AddMilliseconds(-local.Millisecond);

        return At(DateOnly.FromDateTime(roundedUp), TimeOnly.FromDateTime(roundedUp), timeZone);
    }

    /// <summary>
    /// The free slots of <paramref name="day"/> inside the workday, minus the busy time, starting
    /// no earlier than <paramref name="notBefore"/> (the rounded "now" for today, the workday start
    /// otherwise).
    /// </summary>
    public static IReadOnlyList<CalendarBusyInterval> Compute(
        DateOnly day,
        TimeZoneInfo timeZone,
        TimeOnly workdayStart,
        TimeOnly workdayEnd,
        IEnumerable<CalendarBusyInterval> busy,
        DateTimeOffset? notBefore,
        TimeSpan? minimumSlot = null)
    {
        ArgumentNullException.ThrowIfNull(timeZone);
        ArgumentNullException.ThrowIfNull(busy);

        var minimum = minimumSlot ?? DashboardOptions.MinimumSlot;
        var workdayFrom = At(day, workdayStart, timeZone);
        var workdayTo = At(day, workdayEnd, timeZone);
        if (workdayTo <= workdayFrom)
        {
            return [];
        }

        var from = notBefore is { } limit && limit > workdayFrom ? limit : workdayFrom;
        if (from >= workdayTo)
        {
            return [];
        }

        var slots = new List<CalendarBusyInterval>();
        var cursor = from;
        foreach (var interval in busy.OrderBy(interval => interval.Start).ThenBy(interval => interval.End))
        {
            if (interval.End <= cursor)
            {
                continue;
            }

            if (interval.Start > cursor && interval.Start - cursor >= minimum)
            {
                slots.Add(new CalendarBusyInterval(cursor, interval.Start < workdayTo ? interval.Start : workdayTo));
            }

            if (interval.End > cursor)
            {
                cursor = interval.End;
            }

            if (cursor >= workdayTo)
            {
                break;
            }
        }

        if (workdayTo - cursor >= minimum)
        {
            slots.Add(new CalendarBusyInterval(cursor, workdayTo));
        }

        return slots.Where(slot => slot.End > slot.Start && slot.End - slot.Start >= minimum).ToArray();
    }
}
