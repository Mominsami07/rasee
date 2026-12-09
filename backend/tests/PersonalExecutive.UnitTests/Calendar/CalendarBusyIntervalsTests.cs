using PersonalExecutive.Application.Calendar;

namespace PersonalExecutive.UnitTests.Calendar;

/// <summary>
/// <see cref="CalendarBusyIntervals"/>: times only, the same busy rule as the conflicts, and
/// overlapping or touching intervals merged.
/// </summary>
public sealed class CalendarBusyIntervalsTests
{
    private static readonly DateTimeOffset From = new(2026, 3, 24, 0, 0, 0, TimeSpan.FromHours(1));
    private static readonly DateTimeOffset To = From.AddDays(1);

    private static CalendarEvent Event(int startHour, int lengthHours, bool allDay = false, string transparency = CalendarEvent.TransparencyOpaque) =>
        new(
            $"id-{startHour}",
            CalendarEvent.StatusConfirmed,
            "Untrusted summary",
            "Untrusted description",
            null,
            From.AddHours(startHour),
            From.AddHours(startHour + lengthHours),
            allDay,
            transparency,
            null,
            false,
            null);

    [Fact]
    public void Overlapping_and_touching_intervals_are_one_interval()
    {
        var merged = CalendarBusyIntervals.Merge(
            [Event(10, 1), Event(9, 2), Event(11, 1), Event(13, 1)],
            From,
            To);

        Assert.Equal(
            [
                new CalendarBusyInterval(From.AddHours(9), From.AddHours(12)),
                new CalendarBusyInterval(From.AddHours(13), From.AddHours(14)),
            ],
            merged);
    }

    [Fact]
    public void Non_busy_events_contribute_nothing()
    {
        var merged = CalendarBusyIntervals.Merge(
            [Event(9, 1, allDay: true), Event(10, 1, transparency: CalendarEvent.TransparencyTransparent)],
            From,
            To);

        Assert.Empty(merged);
    }

    [Fact]
    public void Events_outside_the_window_are_ignored()
    {
        var merged = CalendarBusyIntervals.Merge([Event(-5, 1), Event(25, 1)], From, To);

        Assert.Empty(merged);
    }
}
