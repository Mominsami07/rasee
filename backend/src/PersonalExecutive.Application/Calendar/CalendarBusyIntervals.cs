namespace PersonalExecutive.Application.Calendar;

/// <summary>
/// One busy interval of the user's calendar: times only, nothing about the event.
/// </summary>
public sealed record CalendarBusyInterval(DateTimeOffset Start, DateTimeOffset End);

/// <summary>
/// The busy intervals of a set of events, pure and unit tested. It is what an assistant tool may
/// see (D-009, D-012: calendar text is untrusted and never reaches a model call with tools), so the
/// result carries times only: no summary, id, link or attendee.
/// <para>
/// The busy rule is the one of <see cref="CalendarEvent.IsBusy"/> (not cancelled, not
/// transparent, not declined by the user, not all-day), reused through
/// <see cref="CalendarConflicts"/>: an event that is not busy contributes nothing at all (an
/// all-day event is not even flagged). Overlapping <b>and touching</b> intervals are merged
/// (<c>10:00-11:00</c> and <c>11:00-12:00</c> become <c>10:00-12:00</c>), so the list is the busy
/// time of the period, sorted by start.
/// </para>
/// </summary>
public static class CalendarBusyIntervals
{
    /// <summary>The merged busy intervals of the busy events that overlap <c>[from, to)</c>.</summary>
    public static IReadOnlyList<CalendarBusyInterval> Merge(
        IEnumerable<CalendarEvent> events,
        DateTimeOffset from,
        DateTimeOffset to)
    {
        ArgumentNullException.ThrowIfNull(events);

        var merged = new List<CalendarBusyInterval>();
        foreach (var calendarEvent in CalendarConflicts.BusyOverlapping(events, from, to))
        {
            if (merged.Count > 0 && calendarEvent.Start <= merged[^1].End)
            {
                // Overlapping or touching the interval being built: extend it.
                var current = merged[^1];
                merged[^1] = current with { End = current.End > calendarEvent.End ? current.End : calendarEvent.End };
            }
            else
            {
                merged.Add(new CalendarBusyInterval(calendarEvent.Start, calendarEvent.End));
            }
        }

        return merged;
    }
}
