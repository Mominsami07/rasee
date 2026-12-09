using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Domain.Calendar;

namespace PersonalExecutive.UnitTests.Calendar;

/// <summary>
/// <see cref="CalendarConflicts"/>: overlapping busy events conflict once per pair with the overlap
/// interval; touching events do not; transparent, declined, cancelled and all-day events never
/// take part; a three-way overlap gives three pairs.
/// </summary>
public sealed class CalendarConflictTests
{
    private static readonly DateTimeOffset Base = new(2026, 3, 24, 9, 0, 0, TimeSpan.Zero);

    private static CalendarEvent Event(
        string id,
        int startHour,
        int endHour,
        string status = CalendarEvent.StatusConfirmed,
        string transparency = CalendarEvent.TransparencyOpaque,
        string? response = null,
        bool allDay = false) =>
        new(
            id,
            status,
            Summary: id,
            Description: null,
            Location: null,
            Start: Base.AddHours(startHour),
            End: Base.AddHours(endHour),
            AllDay: allDay,
            Transparency: transparency,
            MyResponseStatus: response,
            OrganizerSelf: false,
            HtmlLink: null);

    [Fact]
    public void Two_overlapping_busy_events_conflict_with_the_overlap_interval()
    {
        var conflicts = CalendarConflicts.Compute([Event("a", 9, 11), Event("b", 10, 12)]);

        var conflict = Assert.Single(conflicts);
        Assert.Equal(["a", "b"], conflict.EventIds);
        Assert.Equal(Base.AddHours(10), conflict.Start);
        Assert.Equal(Base.AddHours(11), conflict.End);
    }

    [Fact]
    public void Touching_events_are_not_a_conflict()
    {
        Assert.Empty(CalendarConflicts.Compute([Event("a", 9, 10), Event("b", 10, 11)]));
    }

    [Theory]
    [InlineData("transparent")]
    [InlineData("declined")]
    [InlineData("cancelled")]
    [InlineData("all-day")]
    public void Transparent_declined_cancelled_and_all_day_events_are_not_busy(string kind)
    {
        var special = kind switch
        {
            "transparent" => Event("special", 9, 12, transparency: CalendarEvent.TransparencyTransparent),
            "declined" => Event("special", 9, 12, response: CalendarEvent.ResponseDeclined),
            "cancelled" => Event("special", 9, 12, status: CalendarEventStatus.Cancelled),
            _ => Event("special", 9, 12, allDay: true),
        };

        Assert.False(special.IsBusy);
        Assert.Empty(CalendarConflicts.Compute([Event("busy", 10, 11), special]));
    }

    [Fact]
    public void A_three_way_overlap_gives_three_pairs()
    {
        var conflicts = CalendarConflicts.Compute([Event("a", 9, 12), Event("b", 10, 13), Event("c", 11, 14)]);

        Assert.Equal(3, conflicts.Count);
        Assert.Equal(
            [("a", "b"), ("a", "c"), ("b", "c")],
            conflicts.Select(conflict => (conflict.FirstEventId, conflict.SecondEventId)));
    }

    [Fact]
    public void The_busy_events_overlapping_an_interval_are_returned_in_order()
    {
        var overlapping = CalendarConflicts.BusyOverlapping(
            [Event("late", 11, 12), Event("early", 9, 10), Event("free", 9, 12, transparency: CalendarEvent.TransparencyTransparent)],
            Base.AddHours(9).AddMinutes(30),
            Base.AddHours(11).AddMinutes(30));

        Assert.Equal(["early", "late"], overlapping.Select(entry => entry.Id));
    }
}
