namespace PersonalExecutive.Application.Calendar;

/// <summary>
/// The local conflict computation (D-012), pure and unit tested. No AI, no network.
/// <para>
/// Only <b>busy</b> events take part: <c>status=cancelled</c>, <c>transparency=transparent</c>,
/// declined by the user and all-day events are never busy (see
/// <see cref="CalendarEvent.IsBusy"/>). Two busy events conflict when they truly overlap
/// (<c>a.Start &lt; b.End &amp;&amp; b.Start &lt; a.End</c>): an event that ends exactly when the
/// next one starts is not a conflict. Each pair is reported once, with the overlap interval.
/// </para>
/// </summary>
public static class CalendarConflicts
{
    /// <summary>Every conflicting pair of busy events, ordered by the overlap start.</summary>
    public static IReadOnlyList<CalendarConflict> Compute(IEnumerable<CalendarEvent> events)
    {
        ArgumentNullException.ThrowIfNull(events);

        // A stable order (start, then id) makes the pairs deterministic whatever Google's order is.
        var busy = events
            .Where(calendarEvent => calendarEvent.IsBusy && calendarEvent.Start < calendarEvent.End)
            .OrderBy(calendarEvent => calendarEvent.Start)
            .ThenBy(calendarEvent => calendarEvent.Id, StringComparer.Ordinal)
            .ToArray();

        var conflicts = new List<CalendarConflict>();
        for (var first = 0; first < busy.Length; first++)
        {
            for (var second = first + 1; second < busy.Length; second++)
            {
                var a = busy[first];
                var b = busy[second];

                // Sorted by start, so b can only begin before a ends; a.Start < b.End is the one
                // remaining condition (touching end == start is not an overlap).
                if (b.Start >= a.End)
                {
                    // Later events start even later: none of them can overlap a either.
                    break;
                }

                conflicts.Add(new CalendarConflict(
                    a.Id,
                    b.Id,
                    Start: b.Start > a.Start ? b.Start : a.Start,
                    End: a.End < b.End ? a.End : b.End));
            }
        }

        return conflicts.OrderBy(conflict => conflict.Start).ThenBy(conflict => conflict.FirstEventId, StringComparer.Ordinal).ToArray();
    }

    /// <summary>The busy events that overlap the half-open interval <c>[start, end)</c>.</summary>
    public static IReadOnlyList<CalendarEvent> BusyOverlapping(
        IEnumerable<CalendarEvent> events,
        DateTimeOffset start,
        DateTimeOffset end)
    {
        ArgumentNullException.ThrowIfNull(events);

        return events
            .Where(calendarEvent => calendarEvent.IsBusy && calendarEvent.Start < end && start < calendarEvent.End)
            .OrderBy(calendarEvent => calendarEvent.Start)
            .ThenBy(calendarEvent => calendarEvent.Id, StringComparer.Ordinal)
            .ToArray();
    }
}
