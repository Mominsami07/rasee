using PersonalExecutive.Application.Common;
using PersonalExecutive.UnitTests.Tasks;

namespace PersonalExecutive.UnitTests.Common;

public sealed class SystemClockTests
{
    // 2026-12-08T23:30:00Z is already 2026-12-09 in Berlin (UTC+1), but still 12-08 in UTC.
    private static readonly TimeZoneInfo Berlin =
        TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    private static SystemClock CreateClock(string utcInstant, TimeZoneInfo zone) =>
        new(new FakeTimeProvider(DateTimeOffset.Parse(utcInstant, System.Globalization.CultureInfo.InvariantCulture)), zone);

    [Fact]
    public void Today_uses_the_configured_time_zone_not_utc()
    {
        var clock = CreateClock("2026-12-08T23:30:00Z", Berlin);

        Assert.Equal(new DateOnly(2026, 12, 9), clock.Today);
        Assert.Equal(new DateOnly(2026, 12, 8), DateOnly.FromDateTime(clock.UtcNow.UtcDateTime));
    }

    [Fact]
    public void Today_is_still_the_previous_day_just_before_midnight_in_the_zone()
    {
        var clock = CreateClock("2026-12-08T22:59:59Z", Berlin);

        Assert.Equal(new DateOnly(2026, 12, 8), clock.Today);
    }

    [Fact]
    public void Today_in_a_negative_offset_zone_lags_utc()
    {
        var newYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        var clock = CreateClock("2026-12-09T02:00:00Z", newYork);

        Assert.Equal(new DateOnly(2026, 12, 8), clock.Today);
    }

    [Fact]
    public void UtcNow_comes_from_the_time_provider()
    {
        var provider = new FakeTimeProvider(DateTimeOffset.Parse("2026-01-02T03:04:05Z", System.Globalization.CultureInfo.InvariantCulture));
        var clock = new SystemClock(provider, TimeZoneInfo.Utc);

        Assert.Equal(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), clock.UtcNow);

        provider.UtcNow = new DateTimeOffset(2027, 5, 6, 7, 8, 9, TimeSpan.Zero);
        Assert.Equal(new DateTimeOffset(2027, 5, 6, 7, 8, 9, TimeSpan.Zero), clock.UtcNow);
    }
}
