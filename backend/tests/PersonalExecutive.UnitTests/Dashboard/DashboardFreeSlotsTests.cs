using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Dashboard;

namespace PersonalExecutive.UnitTests.Dashboard;

/// <summary>
/// <see cref="DashboardFreeSlots"/>: the gaps of the workday between merged busy intervals, at
/// least 15 minutes, starting at "now" rounded up for today, at the workday start for a future
/// date and never for a past date.
/// </summary>
public sealed class DashboardFreeSlotsTests
{
    private static readonly DateOnly Day = new(2026, 12, 8);
    private static readonly TimeOnly WorkdayStart = new(9, 0);
    private static readonly TimeOnly WorkdayEnd = new(17, 0);

    private static TimeZoneInfo Berlin() => DashboardTestSetup.Berlin();

    private static DateTimeOffset At(int hour, int minute = 0, DateOnly? day = null) =>
        DashboardFreeSlots.At(day ?? Day, new TimeOnly(hour, minute), Berlin());

    private static CalendarBusyInterval Busy(int startHour, int startMinute, int endHour, int endMinute) =>
        new(At(startHour, startMinute), At(endHour, endMinute));

    private static IReadOnlyList<(DateTimeOffset Start, DateTimeOffset End)> Slots(
        IEnumerable<CalendarBusyInterval> busy,
        DateTimeOffset? notBefore = null,
        DateOnly? day = null) =>
        DashboardFreeSlots.Compute(day ?? Day, Berlin(), WorkdayStart, WorkdayEnd, busy, notBefore)
            .Select(slot => (slot.Start, slot.End))
            .ToArray();

    [Fact]
    public void Overlapping_busy_blocks_are_merged_and_the_gaps_are_the_slots()
    {
        // busy 10:00-11:00 and 10:30-12:00 merge into 10:00-12:00.
        var busy = CalendarBusyIntervals.Merge(
            [
                DashboardTestSetup.Event("a", Day, 10, 11),
                DashboardTestSetup.Event("b", Day, 10, 12, startMinute: 30),
            ],
            At(0),
            At(0).AddDays(1));

        Assert.Equal([(At(10), At(12))], busy.Select(interval => (interval.Start, interval.End)));

        Assert.Equal([(At(9), At(10)), (At(12), At(17))], Slots(busy));
    }

    [Fact]
    public void A_gap_of_ten_minutes_is_not_a_slot()
    {
        // 10:00-11:00 and 11:10-12:00 leave a 10-minute gap at 11:00.
        var slots = Slots([Busy(10, 0, 11, 0), Busy(11, 10, 12, 0)]);

        Assert.Equal([(At(9), At(10)), (At(12), At(17))], slots);
    }

    [Fact]
    public void A_gap_of_exactly_fifteen_minutes_is_a_slot()
    {
        var slots = Slots([Busy(9, 0, 10, 0), Busy(10, 15, 17, 0)]);

        Assert.Equal([(At(10), At(10, 15))], slots);
    }

    [Fact]
    public void Busy_time_outside_the_workday_is_clipped_and_never_hides_slots()
    {
        var slots = Slots([Busy(7, 0, 10, 0), Busy(16, 0, 19, 0)]);

        Assert.Equal([(At(10), At(16))], slots);
    }

    [Fact]
    public void Today_the_slots_start_at_now_rounded_up_to_the_next_quarter_hour()
    {
        // A fixed clock at 15:07: nothing before 15:15 is offered.
        var clock = DashboardTestSetup.Clock(new DateTimeOffset(2026, 12, 8, 15, 7, 0, TimeSpan.FromHours(1)));
        var notBefore = DashboardFreeSlots.RoundUpToQuarterHour(clock.UtcNow, Berlin());

        Assert.Equal(At(15, 15), notBefore);
        Assert.Equal([(At(15, 15), At(17))], Slots([], notBefore));
    }

    [Fact]
    public void Now_already_on_a_quarter_hour_is_not_rounded_further()
    {
        var notBefore = DashboardFreeSlots.RoundUpToQuarterHour(
            new DateTimeOffset(2026, 12, 8, 15, 15, 0, TimeSpan.FromHours(1)),
            Berlin());

        Assert.Equal(At(15, 15), notBefore);
    }

    [Fact]
    public async Task A_past_date_has_no_free_slots()
    {
        // The service decides this (day < today): past dates cannot be planned any more.
        var service = DashboardServiceTests.Create(clock: DashboardTestSetup.Clock()).Service;

        var briefing = await service.GetBriefingAsync(Day.AddDays(-1), CancellationToken.None);

        Assert.Empty(briefing.Calendar.FreeSlots);
    }

    [Fact]
    public void A_future_date_starts_at_the_workday_start()
    {
        var tomorrow = Day.AddDays(1);

        Assert.Equal([(At(9, day: tomorrow), At(17, day: tomorrow))], Slots([], notBefore: null, day: tomorrow));
    }
}
