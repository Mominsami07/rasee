using PersonalExecutive.Application.Calendar;

namespace PersonalExecutive.UnitTests.Calendar;

/// <summary>
/// <see cref="CalendarWindows"/> and <see cref="CalendarTimeZone"/>: a normal day is 24 hours, a
/// spring-forward day 23 and an autumn day 25 (Europe/Berlin, 2026), and weeks start on Monday.
/// </summary>
public sealed class CalendarWindowTests
{
    private static TimeZoneInfo Berlin() => CalendarTimeZone.Resolve("Europe/Berlin");

    [Fact]
    public void A_normal_day_is_24_hours()
    {
        var window = CalendarWindows.Day(new DateOnly(2026, 3, 24), Berlin());

        Assert.Equal(TimeSpan.FromHours(24), window.Duration);
        Assert.Equal(new DateTimeOffset(2026, 3, 24, 0, 0, 0, TimeSpan.FromHours(1)), window.From);
        Assert.Equal(new DateTimeOffset(2026, 3, 25, 0, 0, 0, TimeSpan.FromHours(1)), window.To);
    }

    [Fact]
    public void The_spring_forward_day_is_23_hours()
    {
        var window = CalendarWindows.Day(new DateOnly(2026, 3, 29), Berlin());

        Assert.Equal(TimeSpan.FromHours(23), window.Duration);
        Assert.Equal(TimeSpan.FromHours(1), window.From.Offset);
        Assert.Equal(TimeSpan.FromHours(2), window.To.Offset);
    }

    [Fact]
    public void The_autumn_day_is_25_hours()
    {
        var window = CalendarWindows.Day(new DateOnly(2026, 10, 25), Berlin());

        Assert.Equal(TimeSpan.FromHours(25), window.Duration);
        Assert.Equal(TimeSpan.FromHours(2), window.From.Offset);
        Assert.Equal(TimeSpan.FromHours(1), window.To.Offset);
    }

    [Fact]
    public void The_week_of_the_spring_change_is_167_hours()
    {
        var window = CalendarWindows.Week(new DateOnly(2026, 3, 23), Berlin());

        Assert.Equal(TimeSpan.FromHours(167), window.Duration);
        Assert.Equal(new DateOnly(2026, 3, 23), window.FirstDay);
        Assert.Equal(new DateOnly(2026, 3, 29), window.LastDay);
    }

    [Theory]
    [InlineData(2026, 3, 23, DayOfWeek.Monday)]
    [InlineData(2026, 3, 24, DayOfWeek.Tuesday)]
    [InlineData(2026, 3, 29, DayOfWeek.Sunday)]
    public void Monday_of_a_week_is_computed_from_any_day(int year, int month, int day, DayOfWeek expected)
    {
        var monday = CalendarWindows.MondayOf(new DateOnly(year, month, day));

        Assert.Equal(expected == DayOfWeek.Monday ? new DateOnly(year, month, day) : new DateOnly(2026, 3, 23), monday);
        Assert.Equal(DayOfWeek.Monday, monday.DayOfWeek);
    }

    [Fact]
    public void A_week_that_does_not_start_on_monday_is_an_error()
    {
        Assert.Throws<ArgumentException>(() => CalendarWindows.Week(new DateOnly(2026, 3, 24), Berlin()));
    }

    [Fact]
    public void An_extreme_date_is_clamped_not_thrown()
    {
        // Year 1 with a positive offset has no representable UTC instant.
        var window = CalendarWindows.Day(DateOnly.MinValue, Berlin());

        Assert.Equal(DateTimeOffset.MinValue, window.From);
    }

    [Fact]
    public void An_unknown_time_zone_id_is_rejected_with_the_key_named()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => CalendarTimeZone.Resolve("Mars/Olympus"));

        Assert.Contains("Calendar:TimeZone", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Mars/Olympus", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_time_zone_means_the_local_zone_and_it_is_reported_as_an_iana_id()
    {
        var zone = CalendarTimeZone.Resolve(null);

        Assert.Same(TimeZoneInfo.Local, zone);
        Assert.False(string.IsNullOrWhiteSpace(CalendarTimeZone.IanaId(zone)));
    }
}
