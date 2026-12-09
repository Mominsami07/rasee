namespace PersonalExecutive.Application.Common;

/// <summary>
/// <see cref="IClock"/> over an injected <see cref="TimeProvider"/> and the user's time zone
/// (<c>App:TimeZone</c>): UTC instants come from the provider, "today" is that instant converted
/// to the configured zone.
/// </summary>
public sealed class SystemClock(TimeProvider timeProvider, TimeZoneInfo timeZone) : IClock
{
    public DateTimeOffset UtcNow => timeProvider.GetUtcNow();

    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(UtcNow, timeZone).DateTime);

    public TimeZoneInfo TimeZone => timeZone;
}
