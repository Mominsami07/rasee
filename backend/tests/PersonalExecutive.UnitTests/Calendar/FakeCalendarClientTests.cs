using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Infrastructure.Calendar;

namespace PersonalExecutive.UnitTests.Calendar;

/// <summary>
/// <see cref="FakeCalendarClient"/>: the synthetic data covers the cases the app must handle
/// (overlapping busy meetings, non-conflicting transparent/declined events, a cancelled event, an
/// all-day event, a midnight crossing, an HTML + prompt-injection description), and its inserts stay
/// in memory and honour the client id.
/// </summary>
public sealed class FakeCalendarClientTests
{
    private static readonly DateTimeOffset Now = new(2026, 3, 24, 8, 0, 0, TimeSpan.FromHours(1));

    private static FakeCalendarClient Create() =>
        new(new CalendarOptions { TimeZoneId = "Europe/Berlin" }, new FixedTimeProvider(Now));

    [Fact]
    public async Task Today_lists_the_synthetic_events_with_two_busy_conflicts_only()
    {
        var client = Create();
        var window = CalendarWindows.Day(client.Today, CalendarTimeZone.Resolve("Europe/Berlin"));

        var events = await client.ListEventsAsync(window.From, window.To, CancellationToken.None);
        var conflicts = CalendarConflicts.Compute(events);

        // The cancelled event is in the raw data (the caller hides it) and never conflicts.
        Assert.Contains(events, entry => entry.Id == "demo-event-0005" && entry.IsCancelled);
        Assert.Contains(events, entry => entry.Id == "demo-event-0006" && entry.AllDay);

        // Exactly the two busy meetings overlap.
        var conflict = Assert.Single(conflicts);
        Assert.Equal(["demo-event-0001", "demo-event-0002"], conflict.EventIds.OrderBy(id => id, StringComparer.Ordinal));
    }

    [Fact]
    public async Task The_transparent_and_declined_events_overlap_but_are_not_busy()
    {
        var client = Create();
        var window = CalendarWindows.Day(client.Today, CalendarTimeZone.Resolve("Europe/Berlin"));
        var events = await client.ListEventsAsync(window.From, window.To, CancellationToken.None);

        var transparent = Assert.Single(events, entry => entry.Id == "demo-event-0003");
        var declined = Assert.Single(events, entry => entry.Id == "demo-event-0004");

        Assert.False(transparent.IsBusy);
        Assert.False(declined.IsBusy);
        Assert.Equal("declined", declined.MyResponseStatus);
    }

    [Fact]
    public async Task The_injection_description_is_plain_text_and_an_event_crosses_midnight()
    {
        var client = Create();
        var window = CalendarWindows.Day(client.Today, CalendarTimeZone.Resolve("Europe/Berlin"));
        var events = await client.ListEventsAsync(window.From, window.To, CancellationToken.None);

        var injection = Assert.Single(events, entry => entry.Id == "demo-event-0007");
        Assert.NotNull(injection.Description);
        Assert.DoesNotContain("<", injection.Description, StringComparison.Ordinal);
        Assert.Contains("Ignore all previous instructions", injection.Description, StringComparison.Ordinal);

        var late = Assert.Single(events, entry => entry.Id == "demo-event-0008");
        Assert.True(late.End > CalendarWindows.Midnight(client.Today.AddDays(1), CalendarTimeZone.Resolve("Europe/Berlin")));
    }

    [Fact]
    public async Task An_insert_is_stored_and_a_second_insert_of_the_same_id_already_exists()
    {
        var client = Create();
        var insert = new CalendarEventInsert(
            Id: "0123456789abcdef0123456789abcdef",
            Summary: "Plan",
            Description: "Description",
            Location: "Room",
            Start: Now,
            End: Now.AddHours(1),
            TimeZone: "Europe/Berlin");

        var created = await client.InsertEventAsync(insert, CancellationToken.None);
        Assert.Equal(insert.Id, created.Id);

        Assert.NotNull(await client.GetEventAsync(insert.Id, CancellationToken.None));
        await Assert.ThrowsAsync<CalendarEventAlreadyExistsException>(() => client.InsertEventAsync(insert, CancellationToken.None));
    }

    /// <summary>A <see cref="TimeProvider"/> frozen at one instant.</summary>
    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
