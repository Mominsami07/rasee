using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Google;
using PersonalExecutive.Domain.Google;
using PersonalExecutive.Infrastructure.Calendar;
using PersonalExecutive.UnitTests.Google;
using PersonalExecutive.UnitTests.TestDoubles;

namespace PersonalExecutive.UnitTests.Calendar;

/// <summary>
/// <see cref="CalendarService"/>: the per-feature scope check runs <b>before</b> any Google call,
/// cancelled events are hidden, and the day/week windows come from <c>Calendar:TimeZone</c>.
/// </summary>
public sealed class CalendarServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 3, 24, 8, 0, 0, TimeSpan.FromHours(1));

    private static GoogleConnection Connection(params string[] scopes) => new()
    {
        Id = Guid.NewGuid(),
        GrantedScopes = string.Join(' ', scopes),
        EncryptedRefreshToken = "stored-ciphertext",
        Status = GoogleConnectionStatus.Connected,
        ConnectedAtUtc = Now,
        UpdatedAtUtc = Now,
    };

    private static (CalendarService Service, CountingCalendarClient Client) Create(
        GoogleConnection? connection,
        bool configured = true)
    {
        var client = new CountingCalendarClient { Mode = configured ? CalendarModes.Live : CalendarModes.Fake };
        var service = new CalendarService(
            client,
            new FakeGoogleConnectionRepository { Item = connection },
            new GoogleOptions { ClientId = configured ? "test-client-id" : null },
            new CalendarOptions { TimeZoneId = "Europe/Berlin" },
            new TestClock(Now),
            new TestLogger<CalendarService>());

        return (service, client);
    }

    [Fact]
    public async Task Without_the_calendar_scope_no_google_call_is_made()
    {
        var (service, client) = Create(Connection(GoogleScopes.GmailReadonly, GoogleScopes.GmailCompose));

        var exception = await Assert.ThrowsAsync<CalendarPermissionMissingException>(() =>
            service.GetDayAsync(new DateOnly(2026, 3, 24), CancellationToken.None));

        Assert.Equal("Reconnect Google to allow Calendar.", exception.Message);
        Assert.Equal(0, client.ListCalls);
        Assert.Equal(0, client.GetCalls);
    }

    [Fact]
    public async Task With_the_calendar_scope_the_day_is_read()
    {
        var (service, client) = Create(Connection(GoogleScopes.CalendarEventsOwned));

        var response = await service.GetDayAsync(new DateOnly(2026, 3, 24), CancellationToken.None);

        Assert.Equal(1, client.ListCalls);
        Assert.Equal(CalendarWindows.Day(new DateOnly(2026, 3, 24), CalendarTimeZone.Resolve("Europe/Berlin")).From, response.From);
        Assert.Equal("Europe/Berlin", response.TimeZone);
    }

    [Fact]
    public async Task No_connection_at_all_is_the_permission_missing_409()
    {
        var (service, client) = Create(connection: null);

        await Assert.ThrowsAsync<CalendarPermissionMissingException>(() => service.GetWeekAsync(null, CancellationToken.None));
        Assert.Equal(0, client.ListCalls);
    }

    [Fact]
    public async Task Fake_mode_serves_without_a_connection_row()
    {
        var (service, _) = Create(connection: null, configured: false);

        var response = await service.GetDayAsync(null, CancellationToken.None);

        Assert.Equal(CalendarModes.Fake, response.Mode);
        Assert.Equal("Europe/Berlin", response.TimeZone);
    }

    [Fact]
    public async Task Cancelled_events_are_hidden_from_the_view()
    {
        var (service, client) = Create(Connection(GoogleScopes.CalendarEventsOwned));
        client.Events =
        [
            new CalendarEvent("kept", CalendarEvent.StatusConfirmed, "Kept", null, null, Now, Now.AddHours(1), false, "opaque", null, false, null),
            new CalendarEvent("cancelled", "cancelled", "Gone", null, null, Now, Now.AddHours(1), false, "opaque", null, false, null),
        ];

        var response = await service.GetDayAsync(new DateOnly(2026, 3, 24), CancellationToken.None);

        Assert.Equal(["kept"], response.Events.Select(entry => entry.Id));
    }

    [Fact]
    public async Task The_week_of_a_spring_change_day_is_167_hours()
    {
        var (service, _) = Create(Connection(GoogleScopes.CalendarEventsOwned));

        var response = await service.GetWeekAsync(new DateOnly(2026, 3, 23), CancellationToken.None);

        Assert.Equal(TimeSpan.FromHours(167), response.To - response.From);
    }

    /// <summary>Records how often it is called and returns fixed events.</summary>
    private sealed class CountingCalendarClient : ICalendarClient
    {
        public string Mode { get; set; } = CalendarModes.Live;

        public int ListCalls { get; private set; }

        public int GetCalls { get; private set; }

        public IReadOnlyList<CalendarEvent> Events { get; set; } = [];

        public Task<IReadOnlyList<CalendarEvent>> ListEventsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        {
            ListCalls++;
            return Task.FromResult(Events);
        }

        public Task<CalendarEvent> InsertEventAsync(CalendarEventInsert insert, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("A read never inserts.");

        public Task<CalendarEvent?> GetEventAsync(string id, CancellationToken cancellationToken)
        {
            GetCalls++;
            return Task.FromResult(Events.FirstOrDefault(entry => entry.Id == id));
        }
    }
}
