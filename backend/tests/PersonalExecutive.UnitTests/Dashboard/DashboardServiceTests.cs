using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Dashboard;
using PersonalExecutive.Application.Google;
using PersonalExecutive.Domain.Google;
using PersonalExecutive.Domain.Tasks;
using PersonalExecutive.UnitTests.Google;
using PersonalExecutive.UnitTests.TestDoubles;
using static PersonalExecutive.UnitTests.Dashboard.DashboardTestSetup;

namespace PersonalExecutive.UnitTests.Dashboard;

/// <summary>
/// <see cref="DashboardService"/>: the briefing's task sections, the calendar facts (busy rule,
/// all-day count, free slots per date), the four calendar states (never an exception), and the
/// daily summary's dates in the planning zone.
/// </summary>
public sealed class DashboardServiceTests
{
    /// <summary>The service over in-memory data, with a fixed clock in the planning zone.</summary>
    internal static (DashboardService Service, DashboardTaskRepository Tasks, DashboardCalendarClient Calendar, FakeGoogleConnectionRepository Connections) Create(
        FixedClock? clock = null,
        GoogleConnection? connection = null,
        bool configured = true,
        DashboardOptions? options = null,
        CalendarOptions? calendarOptions = null)
    {
        var tasks = new DashboardTaskRepository();
        var calendar = new DashboardCalendarClient();
        var connections = new FakeGoogleConnectionRepository { Item = connection };

        var service = new DashboardService(
            tasks,
            calendar,
            connections,
            new GoogleOptions { ClientId = configured ? "test-client-id" : null },
            calendarOptions ?? new CalendarOptions { TimeZoneId = "Europe/Berlin" },
            options ?? Options(),
            clock ?? Clock(),
            new TestLogger<DashboardService>());

        return (service, tasks, calendar, connections);
    }

    /// <summary>The connection row granted the given scopes, connected.</summary>
    private static GoogleConnection Connection(params string[] scopes) => new()
    {
        Id = Guid.NewGuid(),
        GrantedScopes = string.Join(' ', scopes),
        EncryptedRefreshToken = "stored-ciphertext",
        Status = GoogleConnectionStatus.Connected,
        ConnectedAtUtc = Now,
        UpdatedAtUtc = Now,
    };

    private static async Task<DashboardBriefingResponse> BriefingAsync(
        (DashboardService Service, DashboardTaskRepository Tasks, DashboardCalendarClient Calendar, FakeGoogleConnectionRepository Connections) setup,
        DateOnly? date = null) =>
        await setup.Service.GetBriefingAsync(date, CancellationToken.None);

    // --- the calendar facts (busy rule and all-day) --------------------------------------

    [Fact]
    public async Task All_day_events_are_counted_but_not_busy_and_cancelled_transparent_and_declined_events_are_not_busy()
    {
        var setup = Create(connection: Connection(GoogleScopes.CalendarEventsOwned));
        setup.Calendar.Events =
        [
            Event("busy", Today, 10, 11),
            Event("all-day", Today, 0, 0, allDay: true),
            Event("cancelled", Today, 12, 13, status: CalendarEventStatus.Cancelled),
            Event("transparent", Today, 12, 13, transparency: CalendarEvent.TransparencyTransparent),
            Event("declined", Today, 12, 13, myResponseStatus: CalendarEvent.ResponseDeclined),
        ];

        var briefing = await BriefingAsync(setup);

        Assert.Equal(DashboardCalendarStates.Ok, briefing.Calendar.State);
        Assert.Equal(1, briefing.Calendar.AllDayEventCount);
        Assert.Equal([(At(10), At(11))], briefing.Calendar.Busy.Select(interval => (interval.Start, interval.End)));
        // Today's slots start at "now" (10:00, already on a quarter hour), so the busy 10:00-11:00
        // leaves 11:00-17:00 only; the non-busy events block nothing.
        Assert.Equal([(At(11), At(17))], briefing.Calendar.FreeSlots.Select(slot => (slot.Start, slot.End)));
        // The cancelled event is hidden like the day endpoint; the others are listed.
        Assert.Equal(
            ["all-day", "busy", "declined", "transparent"],
            briefing.Calendar.Events.Select(entry => entry.Id).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task The_briefing_lists_the_same_event_items_as_the_day_endpoint()
    {
        var setup = Create(connection: Connection(GoogleScopes.CalendarEventsOwned));
        setup.Calendar.Events = [Event("first", Today, 9, 11), Event("second", Today, 10, 12)];

        var briefing = await BriefingAsync(setup);

        var service = new CalendarService(
            setup.Calendar,
            setup.Connections,
            new GoogleOptions { ClientId = "test-client-id" },
            new CalendarOptions { TimeZoneId = "Europe/Berlin" },
            Clock(),
            new TestLogger<CalendarService>());
        var day = await service.GetDayAsync(Today, CancellationToken.None);

        Assert.Equal(Project(day.Events), Project(briefing.Calendar.Events));
        Assert.Equal(Project(day.Conflicts), Project(CalendarService.Summarize(setup.Calendar.Events).Conflicts));
    }

    // --- free slots per date -------------------------------------------------------------

    [Fact]
    public async Task Today_the_free_slots_start_at_now_rounded_up()
    {
        // 15:07 in Berlin.
        var clock = Clock(new DateTimeOffset(2026, 12, 8, 15, 7, 0, TimeSpan.FromHours(1)));
        var setup = Create(clock: clock, connection: Connection(GoogleScopes.CalendarEventsOwned));

        var briefing = await BriefingAsync(setup);

        Assert.Equal([(At(15, 15), At(17))], briefing.Calendar.FreeSlots.Select(slot => (slot.Start, slot.End)));
    }

    [Fact]
    public async Task A_future_date_starts_at_the_workday_start()
    {
        var setup = Create(connection: Connection(GoogleScopes.CalendarEventsOwned));
        var tomorrow = Today.AddDays(1);

        var briefing = await BriefingAsync(setup, tomorrow);

        Assert.Equal(
            [(At(9, day: tomorrow), At(17, day: tomorrow))],
            briefing.Calendar.FreeSlots.Select(slot => (slot.Start, slot.End)));
    }

    // --- the calendar states: the tasks part always works --------------------------------

    [Fact]
    public async Task A_gmail_only_grant_is_permission_missing_without_a_calendar_call_and_keeps_the_tasks()
    {
        var setup = Create(connection: Connection(GoogleScopes.GmailReadonly, GoogleScopes.GmailCompose));
        setup.Tasks.Items.Add(Task("Overdue", dueDate: Today.AddDays(-1)));

        var briefing = await BriefingAsync(setup);

        Assert.Equal(DashboardCalendarStates.PermissionMissing, briefing.Calendar.State);
        Assert.Empty(briefing.Calendar.Events);
        Assert.Empty(briefing.Calendar.Busy);
        Assert.Empty(briefing.Calendar.FreeSlots);
        Assert.Equal(0, briefing.Calendar.AllDayEventCount);
        Assert.Equal(0, setup.Calendar.ListCalls);
        Assert.Single(briefing.Tasks.Sections.Overdue);
    }

    [Fact]
    public async Task No_connection_is_not_connected_without_a_calendar_call_and_keeps_the_tasks()
    {
        var setup = Create(connection: null);
        setup.Tasks.Items.Add(Task("Due today", dueDate: Today));

        var briefing = await BriefingAsync(setup);

        Assert.Equal(DashboardCalendarStates.NotConnected, briefing.Calendar.State);
        Assert.Equal(0, setup.Calendar.ListCalls);
        Assert.Single(briefing.Tasks.Sections.DueToday);
        Assert.Equal(new DashboardTaskCounts(Overdue: 0, DueToday: 1, Open: 1, InProgress: 0), briefing.Tasks.Counts);
    }

    [Fact]
    public async Task An_unavailable_calendar_is_the_unavailable_state_and_keeps_the_tasks()
    {
        foreach (var failure in new Exception[] { new CalendarUnavailableException(), new CalendarTooManyPagesException() })
        {
            var setup = Create(connection: Connection(GoogleScopes.CalendarEventsOwned));
            setup.Calendar.Failure = failure;
            setup.Tasks.Items.Add(Task("In progress", TaskStatus.InProgress));

            var briefing = await BriefingAsync(setup);

            Assert.Equal(DashboardCalendarStates.Unavailable, briefing.Calendar.State);
            Assert.Empty(briefing.Calendar.Events);
            Assert.Single(briefing.Tasks.Sections.InProgress);
            Assert.Equal(1, setup.Calendar.ListCalls);
        }
    }

    [Fact]
    public async Task A_refused_calendar_is_unavailable_never_an_exception()
    {
        var setup = Create(connection: Connection(GoogleScopes.CalendarEventsOwned));
        setup.Calendar.Failure = new CalendarRequestException("accessNotConfigured", 403);

        var briefing = await BriefingAsync(setup);

        Assert.Equal(DashboardCalendarStates.Unavailable, briefing.Calendar.State);
    }

    [Fact]
    public async Task Fake_mode_reads_the_fake_calendar_without_a_connection_row()
    {
        var setup = Create(connection: null, configured: false);
        setup.Calendar.Mode = CalendarModes.Fake;
        setup.Calendar.Events = [Event("demo", Today, 10, 11)];

        var briefing = await BriefingAsync(setup);

        Assert.Equal(DashboardCalendarStates.Ok, briefing.Calendar.State);
        Assert.Equal(1, setup.Calendar.ListCalls);
    }

    // --- the briefing header -------------------------------------------------------------

    [Fact]
    public async Task The_briefing_reports_the_date_the_zone_and_now()
    {
        var setup = Create(connection: Connection(GoogleScopes.CalendarEventsOwned));

        var briefing = await BriefingAsync(setup);

        Assert.Equal(Today, briefing.Date);
        Assert.Equal("Europe/Berlin", briefing.TimeZone);
        Assert.Equal(Now, briefing.GeneratedAt);
    }

    // --- the daily summary --------------------------------------------------------------

    [Fact]
    public async Task The_summary_uses_the_date_in_the_zone_not_utc()
    {
        // 23:30 in Paris on 2026-12-08 is 22:30Z; 00:30 local on the 9th is 23:30Z on the 8th, so
        // the UTC date would put both on a different day than the user's.
        var paris = CalendarTimeZone.Resolve("Europe/Paris");
        var clock = Clock(new DateTimeOffset(2026, 12, 9, 9, 0, 0, TimeSpan.FromHours(1)), paris);
        var setup = Create(
            clock: clock,
            connection: Connection(GoogleScopes.CalendarEventsOwned),
            calendarOptions: new CalendarOptions { TimeZoneId = "Europe/Paris" });

        var late = Task("Completed late", TaskStatus.Done, completedAt: DateTimeOffset.Parse("2026-12-08T23:30:00+01:00"));
        var afterMidnight = Task("Completed after midnight", TaskStatus.Done, completedAt: DateTimeOffset.Parse("2026-12-09T00:30:00+01:00"));
        var createdLate = Task("Created late", createdAt: DateTimeOffset.Parse("2026-12-08T23:45:00+01:00"));
        var createdNextDay = Task("Created next day", createdAt: DateTimeOffset.Parse("2026-12-09T01:00:00+01:00"));
        setup.Tasks.Items.AddRange([late, afterMidnight, createdLate, createdNextDay]);

        var eighth = await setup.Service.GetSummaryAsync(new DateOnly(2026, 12, 8), CancellationToken.None);
        var ninth = await setup.Service.GetSummaryAsync(new DateOnly(2026, 12, 9), CancellationToken.None);

        // The local date decides: 00:30 on the 9th in Paris is already 23:30Z on the 8th in UTC,
        // yet the task belongs to the 9th; a 23:30 completion on the 8th stays on the 8th.
        Assert.Equal(new DateOnly(2026, 12, 8), DateOnly.FromDateTime(afterMidnight.CompletedAtUtc!.Value.UtcDateTime));
        Assert.Equal([late.Id], eighth.Completed.Select(item => item.Id));
        Assert.Equal([createdLate.Id], eighth.Created.Select(item => item.Id));
        Assert.Equal([afterMidnight.Id], ninth.Completed.Select(item => item.Id));
        Assert.Equal([createdNextDay.Id], ninth.Created.Select(item => item.Id));
    }

    [Fact]
    public async Task The_summary_lists_still_overdue_and_counts_events_and_busy_minutes()
    {
        var setup = Create(connection: Connection(GoogleScopes.CalendarEventsOwned));
        setup.Tasks.Items.AddRange(
        [
            Task("Overdue open", dueDate: Today.AddDays(-2)),
            Task("Overdue done", TaskStatus.Done, dueDate: Today.AddDays(-2), completedAt: Now.AddDays(-1)),
            Task("Due today", dueDate: Today),
        ]);
        setup.Calendar.Events =
        [
            Event("meeting", Today, 10, 11),
            Event("overlap", Today, 10, 12, startMinute: 30),
            Event("all-day", Today, 0, 0, allDay: true),
        ];

        var summary = await setup.Service.GetSummaryAsync(Today, CancellationToken.None);

        Assert.Equal(["Overdue open"], summary.StillOverdue.Select(item => item.Title));
        Assert.Equal(DashboardCalendarStates.Ok, summary.Calendar.State);
        Assert.Equal(3, summary.Calendar.EventCount);
        // 10:00-11:00 and 10:30-12:00 merge into 10:00-12:00: two hours, the all-day event is not busy.
        Assert.Equal(120, summary.Calendar.BusyMinutes);
    }

    [Fact]
    public async Task The_summary_calendar_state_is_permission_missing_for_a_gmail_only_grant()
    {
        var setup = Create(connection: Connection(GoogleScopes.GmailReadonly, GoogleScopes.GmailCompose));

        var summary = await setup.Service.GetSummaryAsync(Today, CancellationToken.None);

        Assert.Equal(DashboardCalendarStates.PermissionMissing, summary.Calendar.State);
        Assert.Equal(0, summary.Calendar.EventCount);
        Assert.Equal(0, summary.Calendar.BusyMinutes);
        Assert.Equal(0, setup.Calendar.ListCalls);
    }

    [Fact]
    public async Task The_briefing_reads_the_task_list_once_and_writes_nothing()
    {
        var setup = Create(connection: Connection(GoogleScopes.CalendarEventsOwned));

        await BriefingAsync(setup);

        Assert.Equal(1, setup.Tasks.ListAllCalls);
        Assert.Equal(0, setup.Connections.SaveCount);
    }

    private static DateTimeOffset At(int hour, int minute = 0, DateOnly? day = null) =>
        DashboardFreeSlots.At(day ?? Today, new TimeOnly(hour, minute), Berlin());

    /// <summary>The comparable fields of event entries as text (records hold lists, tuples boxed as objects compare by reference).</summary>
    private static string[] Project(IReadOnlyList<CalendarEventSummary> events) =>
        events.Select(entry => string.Join(
            '|',
            entry.Id,
            entry.Summary,
            entry.Start.ToString("o"),
            entry.End.ToString("o"),
            entry.AllDay,
            entry.Busy,
            entry.Status,
            string.Join(',', entry.ConflictIds))).ToArray();

    /// <summary>The comparable fields of conflict entries as text.</summary>
    private static string[] Project(IReadOnlyList<CalendarConflictEntry> conflicts) =>
        conflicts.Select(entry => string.Join('|', entry.Start.ToString("o"), entry.End.ToString("o"), string.Join(',', entry.EventIds))).ToArray();
}
