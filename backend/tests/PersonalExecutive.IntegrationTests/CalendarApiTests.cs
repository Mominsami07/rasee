using System.Net;
using System.Text.Json;
using PersonalExecutive.IntegrationTests.Infrastructure;

namespace PersonalExecutive.IntegrationTests;

/// <summary>
/// The Calendar reads through the HTTP API in fake mode (no Google client id: the synthetic
/// <see cref="PersonalExecutive.Infrastructure.Calendar.FakeCalendarClient"/>), and the validation
/// paths. Neither needs a database: the reads never touch the connection row in fake mode.
/// </summary>
public sealed class CalendarApiTests
{
    private static ApiFactory FakeModeFactory() => new(ApiFactory.UnreachableConnectionString);

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    [Fact]
    public async Task The_day_view_returns_the_synthetic_events_with_one_conflict()
    {
        await using var factory = FakeModeFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/calendar/day");
        var body = await JsonAsync(response);
        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"Unexpected status {response.StatusCode}: {body}{Environment.NewLine}{string.Join(Environment.NewLine, factory.Logs.Entries.Select(entry => entry.Message))}");

        Assert.Equal("fake", body.GetProperty("mode").GetString());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("timeZone").GetString()));

        var events = body.GetProperty("events").EnumerateArray().ToArray();
        var ids = events.Select(entry => entry.GetProperty("id").GetString()!).ToArray();

        // The cancelled event is hidden; the all-day, transparent, declined events are listed.
        Assert.DoesNotContain("demo-event-0005", ids);
        Assert.Contains("demo-event-0006", ids);
        Assert.Contains("demo-event-0003", ids);
        Assert.Contains("demo-event-0004", ids);
        Assert.False(Assert.Single(events, entry => entry.GetProperty("id").GetString() == "demo-event-0003").GetProperty("busy").GetBoolean());
        Assert.False(Assert.Single(events, entry => entry.GetProperty("id").GetString() == "demo-event-0004").GetProperty("busy").GetBoolean());

        // One conflict: the two busy meetings, each naming the other.
        var conflict = Assert.Single(body.GetProperty("conflicts").EnumerateArray());
        var pair = conflict.GetProperty("eventIds").EnumerateArray().Select(value => value.GetString()).OrderBy(id => id, StringComparer.Ordinal).ToArray();
        Assert.Equal(new string?[] { "demo-event-0001", "demo-event-0002" }, pair);

        var first = Assert.Single(events, entry => entry.GetProperty("id").GetString() == "demo-event-0001");
        Assert.Contains("demo-event-0002", first.GetProperty("conflictIds").EnumerateArray().Select(value => value.GetString()));
    }

    [Fact]
    public async Task The_week_view_covers_monday_to_sunday_and_contains_the_today_conflict()
    {
        await using var factory = FakeModeFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/calendar/week");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await JsonAsync(response);

        var from = body.GetProperty("from").GetDateTimeOffset();
        var to = body.GetProperty("to").GetDateTimeOffset();
        Assert.Equal(DayOfWeek.Monday, from.DayOfWeek);
        Assert.InRange((to - from).TotalDays, 6.9, 7.1);

        Assert.NotEmpty(body.GetProperty("conflicts").EnumerateArray());
    }

    [Theory]
    [InlineData("/api/calendar/day?date=2026-13-01")]
    [InlineData("/api/calendar/day?date=29.03.2026")]
    [InlineData("/api/calendar/week?start=2026-03-24")]
    public async Task A_bad_query_is_400(string path)
    {
        await using var factory = FakeModeFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.NotEmpty((await JsonAsync(response)).GetProperty("errors").EnumerateObject());
    }

    [Fact]
    public async Task A_week_start_that_is_not_a_monday_names_the_start_field()
    {
        await using var factory = FakeModeFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/calendar/week?start=2026-03-24");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await JsonAsync(response)).GetProperty("errors").TryGetProperty("start", out _));
    }

    [Fact]
    public async Task A_monday_start_is_accepted()
    {
        await using var factory = FakeModeFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/calendar/week?start=2026-03-23");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new DateOnly(2026, 3, 23), DateOnly.FromDateTime((await JsonAsync(response)).GetProperty("from").GetDateTimeOffset().DateTime));
    }

    [Fact]
    public async Task The_injection_text_appears_only_as_plain_text_in_the_event_detail()
    {
        await using var factory = FakeModeFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/calendar/events/demo-event-0007");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await JsonAsync(response);

        Assert.Equal("fake", body.GetProperty("mode").GetString());
        var description = body.GetProperty("item").GetProperty("description").GetString();
        Assert.NotNull(description);
        Assert.Contains("Ignore all previous instructions", description, StringComparison.Ordinal);
        Assert.DoesNotContain("<", description, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unknown_event_is_404_and_a_bad_id_is_400()
    {
        await using var factory = FakeModeFactory();
        using var client = factory.CreateClient();

        using (var missing = await client.GetAsync("/api/calendar/events/nope"))
        {
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        }

        using (var bad = await client.GetAsync("/api/calendar/events/bad%20id%21"))
        {
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
            Assert.True((await JsonAsync(bad)).GetProperty("errors").TryGetProperty("id", out _));
        }
    }

    [Fact]
    public async Task Status_features_are_both_true_in_fake_mode()
    {
        await using var factory = FakeModeFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/google/status");
        var features = (await JsonAsync(response)).GetProperty("features");

        Assert.True(features.GetProperty("gmail").GetBoolean());
        Assert.True(features.GetProperty("calendar").GetBoolean());
    }

    [Fact]
    public async Task A_proposal_with_several_bad_fields_reports_all_of_them()
    {
        await using var factory = FakeModeFactory();
        using var client = factory.CreateClient();

        using var response = await client.PostAsync(
            "/api/calendar/proposals",
            new StringContent(
                """{ "summary": " ", "location": "Room\r\nInjected: yes", "start": "not-a-date", "end": "2026-03-24T09:00:00+01:00" }""",
                System.Text.Encoding.UTF8,
                "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await JsonAsync(response)).GetProperty("errors");
        Assert.True(errors.TryGetProperty("summary", out _));
        Assert.True(errors.TryGetProperty("location", out _));
        Assert.True(errors.TryGetProperty("start", out _));
    }
}
