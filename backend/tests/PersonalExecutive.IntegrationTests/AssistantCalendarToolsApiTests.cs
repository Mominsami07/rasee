using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using PersonalExecutive.Application.Assistant;
using PersonalExecutive.IntegrationTests.Infrastructure;

namespace PersonalExecutive.IntegrationTests;

/// <summary>
/// The assistant calendar tool through the HTTP API, against a throwaway database: the scripted
/// <see cref="FakeAiProvider"/> calls <c>propose_calendar_event</c>, and the only effect is a local
/// proposal with source <c>assistant</c>. The Calendar stub proves nothing was inserted into
/// Google (the proposal's conflict check reads with a GET). Google is connected through the real
/// OAuth endpoints with stubbed token and calendar handlers, like <see cref="CalendarProposalApiTests"/>.
/// The AI provider is always the scripted one: no network call is made. They skip without
/// <c>TEST_DATABASE_CONNECTION</c>.
/// </summary>
public sealed class AssistantCalendarToolsApiTests
{
    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    /// <summary>
    /// Connects Google through the real API with every scope, using stubbed token and calendar
    /// handlers, and a scripted AI provider.
    /// </summary>
    private static async Task<(TestDatabase Database, ApiFactory Factory, HttpClient Client, StubHttpMessageHandler Calendar, FakeAiProvider Ai)> ConnectedAsync()
    {
        var database = await TestDatabase.CreateAsync();
        var calendar = new StubHttpMessageHandler();
        var tokens = new StubHttpMessageHandler();
        var ai = new FakeAiProvider();
        var factory = new ApiFactory(database.ConnectionString, migrateOnStartup: true)
        {
            AiProvider = ai,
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
            "{\"access_token\":\"test-access-token\",\"expires_in\":3600,\"refresh_token\":\"test-refresh-token\"," +
            "\"scope\":\"https://www.googleapis.com/auth/gmail.readonly https://www.googleapis.com/auth/gmail.compose https://www.googleapis.com/auth/calendar.events.owned\"}");
        using var callback = await client.GetAsync($"/api/google/oauth/callback?code=synthetic-code&state={Uri.EscapeDataString(state)}");
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);

        return (database, factory, client, calendar, ai);
    }

    private static string ProposeArguments() =>
        JsonSerializer.Serialize(new
        {
            summary = "Planning",
            description = "Agenda",
            location = (string?)null,
            start = "2026-03-25T10:00:00+01:00",
            end = "2026-03-25T11:00:00+01:00",
        });

    [DatabaseFact]
    public async Task The_assistant_propose_calendar_event_tool_stores_an_assistant_proposal_and_never_posts_to_the_calendar()
    {
        var (database, factory, client, calendar, ai) = await ConnectedAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            // The conflict check reads the busy events once (a GET, never a POST).
            calendar.EnqueueForPath("/calendars/primary/events", HttpStatusCode.OK, """{"items":[]}""");

            using var created = await client.PostAsync("/api/assistant/conversations", null);
            created.EnsureSuccessStatusCode();
            var conversationId = (await JsonAsync(created)).GetProperty("id").GetGuid();

            ai.RespondWithToolCalls(new AiToolCall("call_1", "propose_calendar_event", ProposeArguments()));
            ai.Respond("The proposal is saved; approve it on the calendar page.");

            using var turn = await client.PostAsJsonAsync(
                $"/api/assistant/conversations/{conversationId}/messages",
                new { content = "Propose a planning meeting tomorrow at 10" });
            Assert.Equal(HttpStatusCode.OK, turn.StatusCode);

            var action = Assert.Single((await JsonAsync(turn)).GetProperty("actions").EnumerateArray());
            Assert.Equal("propose_calendar_event", action.GetProperty("toolName").GetString());
            Assert.Equal("Executed", action.GetProperty("status").GetString(), ignoreCase: true);
            Assert.Equal("Write", action.GetProperty("risk").GetString(), ignoreCase: true);

            // The stored message never claims Google created anything.
            Assert.Contains(
                "Nothing was added to Google Calendar yet",
                action.GetProperty("result").GetProperty("message").GetString()!,
                StringComparison.Ordinal);

            // A proposal with source assistant exists, proposed. (The list runs its own conflict
            // check: one more calendar read, a GET.)
            calendar.EnqueueForPath("/calendars/primary/events", HttpStatusCode.OK, """{"items":[]}""");
            using var proposals = await client.GetAsync("/api/calendar/proposals");
            Assert.Equal(HttpStatusCode.OK, proposals.StatusCode);
            var proposal = Assert.Single((await JsonAsync(proposals)).EnumerateArray());
            Assert.Equal("assistant", proposal.GetProperty("source").GetString());
            Assert.Equal("proposed", proposal.GetProperty("status").GetString(), ignoreCase: true);
            Assert.Equal("Planning", proposal.GetProperty("summary").GetString());

            // Nothing was inserted into Google Calendar: no POST went to the calendar stub.
            Assert.DoesNotContain(calendar.Requests, request => request.Method == HttpMethod.Post);
        }
    }

    [DatabaseFact]
    public async Task Without_the_calendar_scope_the_assistant_tool_fails_with_the_code_and_stores_no_proposal()
    {
        var database = await TestDatabase.CreateAsync();
        var calendar = new StubHttpMessageHandler();
        var tokens = new StubHttpMessageHandler();
        var ai = new FakeAiProvider();
        var factory = new ApiFactory(database.ConnectionString, migrateOnStartup: true)
        {
            AiProvider = ai,
            GoogleTokenHandler = tokens,
            CalendarHandler = calendar,
        };
        await using (database)
        await using (factory)
        using (var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false }))
        {
            using var start = await client.PostAsync("/api/google/oauth/start", null);
            var authorizationUrl = new Uri((await JsonAsync(start)).GetProperty("authorizationUrl").GetString()!);
            var state = System.Web.HttpUtility.ParseQueryString(authorizationUrl.Query)["state"]!;
            tokens.Enqueue(
                HttpStatusCode.OK,
                "{\"access_token\":\"test-access-token\",\"expires_in\":3600,\"refresh_token\":\"test-refresh-token\"," +
                "\"scope\":\"https://www.googleapis.com/auth/gmail.readonly https://www.googleapis.com/auth/gmail.compose\"}");
            using var callback = await client.GetAsync($"/api/google/oauth/callback?code=synthetic-code&state={Uri.EscapeDataString(state)}");
            Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);

            using var created = await client.PostAsync("/api/assistant/conversations", null);
            var conversationId = (await JsonAsync(created)).GetProperty("id").GetGuid();

            ai.RespondWithToolCalls(new AiToolCall("call_1", "propose_calendar_event", ProposeArguments()));
            ai.Respond("Calendar is not allowed yet.");

            using var turn = await client.PostAsJsonAsync(
                $"/api/assistant/conversations/{conversationId}/messages",
                new { content = "Propose an event" });
            Assert.Equal(HttpStatusCode.OK, turn.StatusCode);

            var action = Assert.Single((await JsonAsync(turn)).GetProperty("actions").EnumerateArray());
            Assert.Equal("Failed", action.GetProperty("status").GetString(), ignoreCase: true);
            Assert.True(action.GetProperty("errors").TryGetProperty("calendar_permission_missing", out _));

            using var proposals = await client.GetAsync("/api/calendar/proposals");
            Assert.Empty((await JsonAsync(proposals)).EnumerateArray());

            // No calendar call at all (not even the conflict check).
            Assert.Equal(0, calendar.CallCount);
        }
    }
}
