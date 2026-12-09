using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using PersonalExecutive.IntegrationTests.Infrastructure;

namespace PersonalExecutive.IntegrationTests;

/// <summary>
/// The Dashboard briefing through the HTTP API, against a throwaway database (D-014): with the
/// Calendar scope and a stub calendar it answers 200 with the tasks classified and the calendar
/// facts; with a Gmail-only grant it still answers 200, reports <c>permissionMissing</c> and makes
/// no calendar call (Google never fails the briefing). Nothing calls the network (stub Google
/// endpoints and a stub calendar handler). These skip without <c>TEST_DATABASE_CONNECTION</c>:
/// they are for the lead to run.
/// </summary>
public sealed class DashboardApiTests
{
    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    /// <summary>The events of a calendar list answer (Google-shaped, one page).</summary>
    private static string EventsJson(params string[] events) => "{\"items\":[" + string.Join(',', events) + "]}";

    private static string EventJson(string id, string start, string end) =>
        "{\"id\":\"" + id + "\",\"status\":\"confirmed\",\"summary\":\"Synthetic\","
        + "\"start\":{\"dateTime\":\"" + start + "\"},\"end\":{\"dateTime\":\"" + end + "\"},"
        + "\"transparency\":\"opaque\",\"htmlLink\":\"https://calendar.example.test/e\"}";

    /// <summary>
    /// Connects Google through the real API with the given granted scope string (the token
    /// response's scope), using stubbed token and calendar handlers.
    /// </summary>
    private static async Task<(TestDatabase Database, ApiFactory Factory, HttpClient Client, StubHttpMessageHandler Calendar)> ConnectedAsync(
        string grantedScope)
    {
        var database = await TestDatabase.CreateAsync();
        var calendar = new StubHttpMessageHandler();
        var tokens = new StubHttpMessageHandler();
        var factory = new ApiFactory(database.ConnectionString, migrateOnStartup: true)
        {
            GoogleTokenHandler = tokens,
            CalendarHandler = calendar,
        };
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var start = await client.PostAsync("/api/google/oauth/start", null);
        start.EnsureSuccessStatusCode();
        var authorizationUrl = new Uri((await JsonAsync(start)).GetProperty("authorizationUrl").GetString()!);
        var state = System.Web.HttpUtility.ParseQueryString(authorizationUrl.Query)["state"]!;

        tokens.Enqueue(
            HttpStatusCode.OK,
            "{\"access_token\":\"test-access-token\",\"expires_in\":3600,\"refresh_token\":\"test-refresh-token\",\"scope\":\"" + grantedScope + "\"}");
        using var callback = await client.GetAsync($"/api/google/oauth/callback?code=synthetic-code&state={Uri.EscapeDataString(state)}");
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);

        return (database, factory, client, calendar);
    }

    private static async Task<Guid> CreateTaskAsync(
        HttpClient client,
        string title,
        string? dueDate = null,
        string? priority = null)
    {
        var body = JsonSerializer.Serialize(new { title, dueDate, priority });
        using var created = await client.PostAsync(
            "/api/tasks",
            new StringContent(body, System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await JsonAsync(created)).GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task Both_dashboard_endpoints_are_in_the_swagger_document()
    {
        await using var factory = new ApiFactory(ApiFactory.UnreachableConnectionString);
        using var client = factory.CreateClient();

        var paths = JsonDocument.Parse(await client.GetStringAsync("/swagger/v1/swagger.json")).RootElement.GetProperty("paths");

        Assert.True(paths.TryGetProperty("/api/dashboard/briefing", out var briefing));
        Assert.True(briefing.TryGetProperty("get", out _));
        Assert.True(paths.TryGetProperty("/api/dashboard/summary", out var summary));
        Assert.True(summary.TryGetProperty("get", out _));
    }

    [DatabaseFact]
    public async Task The_briefing_classifies_the_tasks_and_reads_the_calendar_with_the_calendar_scope()
    {
        var (database, factory, client, calendar) = await ConnectedAsync(
            "https://www.googleapis.com/auth/calendar.events.owned");
        await using (database)
        await using (factory)
        using (client)
        {
            // Two tasks: one overdue, one due today (the API's "today" is the machine's zone here).
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.Local).DateTime);
            var dateFormat = System.Globalization.CultureInfo.InvariantCulture;
            var overdue = await CreateTaskAsync(client, "Overdue task", today.AddDays(-2).ToString("yyyy-MM-dd", dateFormat));
            var dueToday = await CreateTaskAsync(client, "Due today task", today.ToString("yyyy-MM-dd", dateFormat), priority: "high");

            calendar.EnqueueForPath(
                "/calendars/primary/events",
                HttpStatusCode.OK,
                EventsJson(EventJson("event-1", "2026-03-24T10:00:00Z", "2026-03-24T11:00:00Z")));

            using var response = await client.GetAsync("/api/dashboard/briefing");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var briefing = await JsonAsync(response);
            var tasks = briefing.GetProperty("tasks");
            Assert.Equal(overdue, Assert.Single(tasks.GetProperty("sections").GetProperty("overdue").EnumerateArray()).GetProperty("id").GetGuid());
            Assert.Equal(dueToday, Assert.Single(tasks.GetProperty("sections").GetProperty("dueToday").EnumerateArray()).GetProperty("id").GetGuid());
            Assert.Equal(2, tasks.GetProperty("counts").GetProperty("open").GetInt32());
            Assert.Equal(1, tasks.GetProperty("counts").GetProperty("overdue").GetInt32());

            var day = briefing.GetProperty("calendar");
            Assert.Equal("ok", day.GetProperty("state").GetString());
            Assert.Equal(1, day.GetProperty("events").GetArrayLength());
            Assert.Equal(1, calendar.CallCount);
        }
    }

    [DatabaseFact]
    public async Task A_gmail_only_grant_gives_permission_missing_and_no_calendar_call()
    {
        var (database, factory, client, calendar) = await ConnectedAsync(
            "https://www.googleapis.com/auth/gmail.readonly https://www.googleapis.com/auth/gmail.compose");
        await using (database)
        await using (factory)
        using (client)
        {
            await CreateTaskAsync(client, "A task");

            using var response = await client.GetAsync("/api/dashboard/briefing");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var briefing = await JsonAsync(response);
            Assert.Equal("permissionMissing", briefing.GetProperty("calendar").GetProperty("state").GetString());
            Assert.Equal(0, briefing.GetProperty("calendar").GetProperty("events").GetArrayLength());
            Assert.Equal(0, calendar.CallCount);
            Assert.Equal(1, briefing.GetProperty("tasks").GetProperty("counts").GetProperty("open").GetInt32());
        }
    }

    [DatabaseFact]
    public async Task A_bad_date_is_a_400_with_the_date_error_for_the_briefing_and_the_summary()
    {
        var (database, factory, client, _) = await ConnectedAsync(
            "https://www.googleapis.com/auth/calendar.events.owned");
        await using (database)
        await using (factory)
        using (client)
        {
            foreach (var path in new[] { "/api/dashboard/briefing?date=bad", "/api/dashboard/summary?date=bad" })
            {
                using var response = await client.GetAsync(path);

                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                var problem = await JsonAsync(response);
                Assert.True(problem.GetProperty("errors").TryGetProperty("date", out var errors), $"no date error for {path}");
                Assert.NotEmpty(errors.EnumerateArray());
            }
        }
    }

    [DatabaseFact]
    public async Task The_summary_reports_completed_and_created_tasks_of_the_day()
    {
        var (database, factory, client, calendar) = await ConnectedAsync(
            "https://www.googleapis.com/auth/calendar.events.owned");
        await using (database)
        await using (factory)
        using (client)
        {
            var id = await CreateTaskAsync(client, "Finish me");
            using var done = await client.PatchAsync(
                $"/api/tasks/{id}/status",
                JsonContent.Create(new { status = "done" }));
            Assert.Equal(HttpStatusCode.OK, done.StatusCode);

            // The summary reads the day's events once (event count and busy minutes).
            calendar.EnqueueForPath("/calendars/primary/events", HttpStatusCode.OK, """{"items":[]}""");
            using var response = await client.GetAsync("/api/dashboard/summary");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var summary = await JsonAsync(response);
            Assert.Equal(id, Assert.Single(summary.GetProperty("completed").EnumerateArray()).GetProperty("id").GetGuid());
            Assert.Equal(id, Assert.Single(summary.GetProperty("created").EnumerateArray()).GetProperty("id").GetGuid());
        }
    }
}
