using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using PersonalExecutive.IntegrationTests.Infrastructure;

namespace PersonalExecutive.IntegrationTests;

/// <summary>
/// The per-feature scope rule of D-012 and the approval gate through the HTTP API, against a
/// throwaway database: a Gmail-only grant still serves Gmail but answers Calendar with a 409
/// <c>calendar_permission_missing</c> without calling the calendar; an approve creates the event
/// once; and two parallel approves insert exactly once. Nothing calls the network (stub Google
/// endpoints and a stub calendar handler). They skip without <c>TEST_DATABASE_CONNECTION</c>.
/// </summary>
public sealed class CalendarProposalApiTests
{
    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static string TokenJson =>
        "{\"access_token\":\"test-access-token\",\"expires_in\":3600,\"refresh_token\":\"test-refresh-token\",\"scope\":\"gmail.readonly gmail.compose calendar.events.owned\"}";

    private static string EventJson(string id) =>
        "{\"id\":\"" + id + "\",\"status\":\"confirmed\",\"summary\":\"Created\",\"start\":{\"dateTime\":\"2026-03-24T10:00:00Z\"},\"end\":{\"dateTime\":\"2026-03-24T11:00:00Z\"},\"htmlLink\":\"https://calendar.example.test/e\"}";

    private const string ListJson = """{"items":[]}""";

    /// <summary>
    /// Connects Google through the real API with the given granted scope string (the token
    /// response's scope), using stubbed token and calendar handlers.
    /// </summary>
    private static async Task<(TestDatabase Database, ApiFactory Factory, HttpClient Client, StubHttpMessageHandler Calendar, StubHttpMessageHandler Tokens)> ConnectedAsync(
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

        return (database, factory, client, calendar, tokens);
    }

    private static StringContent ProposalBody(string? summary = "Planning") =>
        new(
            JsonSerializer.Serialize(new
            {
                summary,
                description = "Agenda",
                location = "Room 1",
                start = "2026-03-24T10:00:00+01:00",
                end = "2026-03-24T11:00:00+01:00",
            }),
            System.Text.Encoding.UTF8,
            "application/json");

    [DatabaseFact]
    public async Task A_gmail_only_grant_keeps_gmail_working_and_calendar_answers_409_without_a_calendar_call()
    {
        var (database, factory, client, calendar, _) = await ConnectedAsync(
            "https://www.googleapis.com/auth/gmail.readonly https://www.googleapis.com/auth/gmail.compose");
        await using (database)
        await using (factory)
        using (client)
        {
            // Gmail still works: the connection has exactly its two scopes, and the Gmail call is
            // not a Calendar permission error (here the Gmail stub has nothing queued, so the live
            // client reports Gmail unavailable, 503: its own problem, never a 409).
            using (var gmailResponse = await client.GetAsync("/api/gmail/messages"))
            {
                Assert.NotEqual(HttpStatusCode.Conflict, gmailResponse.StatusCode);
            }

            using var day = await client.GetAsync("/api/calendar/day");
            Assert.Equal(HttpStatusCode.Conflict, day.StatusCode);
            var problem = await JsonAsync(day);
            Assert.Equal("calendar_permission_missing", problem.GetProperty("code").GetString());
            Assert.EndsWith("calendar_permission_missing", problem.GetProperty("type").GetString()!, StringComparison.Ordinal);
            Assert.Equal("Reconnect Google to allow Calendar.", problem.GetProperty("detail").GetString());

            // No Google call was made for the calendar.
            Assert.Equal(0, calendar.CallCount);

            using var status = await client.GetAsync("/api/google/status");
            var features = (await JsonAsync(status)).GetProperty("features");
            Assert.True(features.GetProperty("gmail").GetBoolean());
            Assert.False(features.GetProperty("calendar").GetBoolean());
        }
    }

    [DatabaseFact]
    public async Task An_approve_creates_the_event_once_with_the_honest_message()
    {
        var (database, factory, client, calendar, _) = await ConnectedAsync(
            "https://www.googleapis.com/auth/gmail.readonly https://www.googleapis.com/auth/gmail.compose https://www.googleapis.com/auth/calendar.events.owned");
        await using (database)
        await using (factory)
        using (client)
        {
            calendar.EnqueueForPath("/calendars/primary/events", HttpStatusCode.OK, ListJson);
            using var created = await client.PostAsync("/api/calendar/proposals", ProposalBody());
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            var proposal = await JsonAsync(created);
            var id = proposal.GetProperty("id").GetGuid();
            Assert.Equal("proposed", proposal.GetProperty("status").GetString(), ignoreCase: true);

            calendar.EnqueueForPath("/calendars/primary/events", HttpStatusCode.OK, EventJson(id.ToString("N")));
            using var approved = await client.PostAsync($"/api/calendar/proposals/{id}/approve", null);
            Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
            var decision = await JsonAsync(approved);
            Assert.Equal("created", decision.GetProperty("status").GetString(), ignoreCase: true);
            Assert.Equal("Event created in your Google Calendar. No invitations were sent.", decision.GetProperty("message").GetString());

            // A second approve is a 409: the proposal is claimed once.
            using var second = await client.PostAsync($"/api/calendar/proposals/{id}/approve", null);
            Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);

            // One insert request (the list read of the proposal creation is a GET).
            Assert.Equal(1, calendar.Requests.Count(request => request.Method == HttpMethod.Post));
        }
    }

    [DatabaseFact]
    public async Task Two_parallel_approves_insert_exactly_once()
    {
        var (database, factory, client, calendar, _) = await ConnectedAsync(
            "https://www.googleapis.com/auth/calendar.events.owned");
        await using (database)
        await using (factory)
        using (client)
        {
            calendar.EnqueueForPath("/calendars/primary/events", HttpStatusCode.OK, ListJson);
            using var created = await client.PostAsync("/api/calendar/proposals", ProposalBody());
            var id = (await JsonAsync(created)).GetProperty("id").GetGuid();

            calendar.EnqueueForPath("/calendars/primary/events", HttpStatusCode.OK, EventJson(id.ToString("N")));
            var first = client.PostAsync($"/api/calendar/proposals/{id}/approve", null);
            var second = client.PostAsync($"/api/calendar/proposals/{id}/approve", null);
            var responses = await Task.WhenAll(first, second);

            Assert.Equal(1, calendar.Requests.Count(request => request.Method == HttpMethod.Post));
            Assert.Single(responses, response => response.IsSuccessStatusCode);
            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [DatabaseFact]
    public async Task A_proposal_with_a_half_hour_offset_is_stored_and_read_back_as_the_same_instant()
    {
        var (database, factory, client, calendar, _) = await ConnectedAsync(
            "https://www.googleapis.com/auth/calendar.events.owned");
        await using (database)
        await using (factory)
        using (client)
        {
            // One list for the conflict check of the POST and one for the GET.
            calendar.EnqueueForPath("/calendars/primary/events", HttpStatusCode.OK, ListJson);
            calendar.EnqueueForPath("/calendars/primary/events", HttpStatusCode.OK, ListJson);
            using var body = new StringContent(
                JsonSerializer.Serialize(new
                {
                    summary = "Half hour",
                    description = "Agenda",
                    location = "Room 1",
                    start = "2026-03-24T15:30:00+05:30",
                    end = "2026-03-24T16:30:00+05:30",
                }),
                System.Text.Encoding.UTF8,
                "application/json");

            using var created = await client.PostAsync("/api/calendar/proposals", body);
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            var proposal = await JsonAsync(created);
            var id = proposal.GetProperty("id").GetGuid();

            using var read = await client.GetAsync($"/api/calendar/proposals/{id}");
            Assert.Equal(HttpStatusCode.OK, read.StatusCode);
            var item = await JsonAsync(read);

            // The same instant as sent (11:00Z / 10:30Z), shown in the calendar's zone.
            Assert.Equal(
                DateTimeOffset.Parse("2026-03-24T15:30:00+05:30", System.Globalization.CultureInfo.InvariantCulture).UtcDateTime,
                item.GetProperty("start").GetDateTimeOffset().UtcDateTime);
            Assert.Equal(
                DateTimeOffset.Parse("2026-03-24T16:30:00+05:30", System.Globalization.CultureInfo.InvariantCulture).UtcDateTime,
                item.GetProperty("end").GetDateTimeOffset().UtcDateTime);
        }
    }
}
