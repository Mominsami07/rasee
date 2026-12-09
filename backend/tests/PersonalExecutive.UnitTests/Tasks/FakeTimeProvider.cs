using PersonalExecutive.Application.Common;
using PersonalExecutive.Domain.Tasks;

namespace PersonalExecutive.UnitTests.Tasks;

/// <summary><see cref="TimeProvider"/> pinned to one instant, for deterministic time tests.</summary>
internal sealed class FakeTimeProvider(DateTimeOffset utcNow) : TimeProvider
{
    public DateTimeOffset UtcNow { get; set; } = utcNow;

    public override DateTimeOffset GetUtcNow() => UtcNow;
}

/// <summary>Fixed clock for service tests that do not care about the zone.</summary>
internal sealed class FakeClock(DateTimeOffset utcNow, DateOnly today, TimeZoneInfo? timeZone = null) : IClock
{
    public DateTimeOffset UtcNow { get; } = utcNow;

    public DateOnly Today { get; } = today;

    public TimeZoneInfo TimeZone { get; } = timeZone ?? TimeZoneInfo.Utc;
}
