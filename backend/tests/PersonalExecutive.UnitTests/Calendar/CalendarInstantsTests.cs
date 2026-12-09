using PersonalExecutive.Application.Calendar;

namespace PersonalExecutive.UnitTests.Calendar;

/// <summary>
/// <see cref="CalendarInstants"/>: the store only accepts UTC instants (Npgsql refuses a
/// <see cref="DateTimeOffset"/> with an offset for <c>timestamptz</c>) and the user reads them in
/// the calendar's zone. Both directions keep the instant.
/// </summary>
public sealed class CalendarInstantsTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(-5)]
    public void ToUtc_keeps_the_instant_and_zeroes_the_offset(int offsetHours)
    {
        var local = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.FromHours(offsetHours));

        var utc = CalendarInstants.ToUtc(local);

        Assert.Equal(TimeSpan.Zero, utc.Offset);
        Assert.Equal(local.UtcDateTime, utc.UtcDateTime);
        Assert.Equal(local, utc);
    }

    [Fact]
    public void ToUtc_of_a_plus_one_input_is_the_previous_hour_in_utc()
    {
        var utc = CalendarInstants.ToUtc(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.FromHours(1)));

        Assert.Equal(new DateTimeOffset(2026, 12, 9, 9, 0, 0, TimeSpan.Zero), utc);
    }

    [Fact]
    public void ToUtc_of_a_minus_five_input_is_five_hours_later_in_utc()
    {
        var utc = CalendarInstants.ToUtc(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.FromHours(-5)));

        Assert.Equal(new DateTimeOffset(2026, 12, 9, 15, 0, 0, TimeSpan.Zero), utc);
    }

    [Fact]
    public void ToZone_shows_the_same_instant_with_the_zone_offset()
    {
        var berlin = new CalendarOptions { TimeZoneId = "Europe/Berlin" }.ResolveTimeZone();
        var stored = new DateTimeOffset(2026, 12, 9, 9, 0, 0, TimeSpan.Zero);

        var shown = CalendarInstants.ToZone(stored, berlin);

        // December: Europe/Berlin is UTC+1, and the instant did not move.
        Assert.Equal(TimeSpan.FromHours(1), shown.Offset);
        Assert.Equal(10, shown.Hour);
        Assert.Equal(stored, shown);
    }
}
