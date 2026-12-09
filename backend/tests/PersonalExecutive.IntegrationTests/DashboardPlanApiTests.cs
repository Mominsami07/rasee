using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Domain.Calendar;
using PersonalExecutive.Infrastructure.Persistence;
using PersonalExecutive.IntegrationTests.Infrastructure;

namespace PersonalExecutive.IntegrationTests;

/// <summary>
/// The AI daily plan endpoints through the HTTP API (D-014), against a throwaway database: the
/// AI provider is the scripted <see cref="FakeAiProvider"/> and the calendar a stub handler, so
/// nothing reaches the network. The plan is stored, its suggestion is approved once (the task
/// really changes), a second approve is a 409, and the calendar stub got no POST.
/// <para>
/// These skip without <c>TEST_DATABASE_CONNECTION</c>: they are for the lead to run.
/// </para>
/// </summary>
public sealed class DashboardPlanApiTests
{
    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static async Task<JsonElement> SendJsonAsync(HttpClient client, HttpMethod method, string path, string? json = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return await JsonAsync(response);
    }

    /// <summary>Connects Google (stubbed token endpoint) and returns the client with the stub calendar.</summary>
    private static async Task<(TestDatabase Database, ApiFactory Factory, HttpClient Client, FakeAiProvider Ai, StubHttpMessageHandler Calendar)> ConnectedAsync()
    {
        var database = await TestDatabase.CreateAsync();
        var ai = new FakeAiProvider();
        var calendar = new StubHttpMessageHandler();
        var tokens = new StubHttpMessageHandler();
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
            "{\"access_token\":\"test-access-token\",\"expires_in\":3600,\"refresh_token\":\"test-refresh-token\","
            + "\"scope\":\"https://www.googleapis.com/auth/calendar.events.owned\"}");
        using var callback = await client.GetAsync($"/api/google/oauth/callback?code=synthetic-code&state={Uri.EscapeDataString(state)}");
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);

        return (database, factory, client, ai, calendar);
    }

    [DatabaseFact]
    public async Task A_plan_is_stored_its_suggestion_is_approved_once_and_the_calendar_gets_no_post()
    {
        var (database, factory, client, ai, calendar) = await ConnectedAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            using (var created = await client.PostAsync(
                       "/api/tasks",
                       new StringContent("""{"title":"Write the report","priority":"low"}""", Encoding.UTF8, "application/json")))
            {
                Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            }

            // The day read answers an empty calendar; the plan answer proposes one priority change.
            calendar.EnqueueForPath("/calendars/primary/events", HttpStatusCode.OK, "{\"items\":[]}");
            ai.Respond("""
                {"summary":"One task today.","blocks":[],"suggestions":[{"kind":"setPriority","taskRef":"T1","value":"High","reason":"It is the only task."}],"assumptions":["No duration was given."]}
                """);

            using var planned = await client.PostAsync(
                "/api/dashboard/plans",
                new StringContent("{}", Encoding.UTF8, "application/json"));
            Assert.Equal(HttpStatusCode.Created, planned.StatusCode);

            var plan = await JsonAsync(planned);
            Assert.Equal("One task today.", plan.GetProperty("summary").GetString());
            Assert.Equal(0, plan.GetProperty("droppedCount").GetInt32());
            Assert.True(plan.TryGetProperty("facts", out var facts));
            Assert.Equal("ok", facts.GetProperty("calendar").GetProperty("state").GetString());

            var suggestion = Assert.Single(plan.GetProperty("suggestions").EnumerateArray());
            var suggestionId = suggestion.GetProperty("id").GetGuid();
            var taskId = suggestion.GetProperty("taskId").GetGuid();
            Assert.Equal("proposed", suggestion.GetProperty("status").GetString(), ignoreCase: true);

            // The AI call had no tools.
            Assert.Empty(Assert.Single(ai.Requests).Tools);

            using (var approved = await client.PostAsync($"/api/dashboard/suggestions/{suggestionId}/approve", null))
            {
                Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
                var decision = await JsonAsync(approved);
                Assert.Equal("applied", decision.GetProperty("status").GetString(), ignoreCase: true);
                Assert.Equal("Change applied to the task.", decision.GetProperty("message").GetString());
            }

            // The task really changed.
            var task = await SendJsonAsync(client, HttpMethod.Get, $"/api/tasks/{taskId}");
            Assert.Equal("High", task.GetProperty("priority").GetString(), ignoreCase: true);

            // A second approve is a 409.
            using (var second = await client.PostAsync($"/api/dashboard/suggestions/{suggestionId}/approve", null))
            {
                Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
            }

            // No block becomes an event in Sprint 5: the calendar stub saw only the day read, no POST.
            Assert.DoesNotContain(calendar.Requests, request => request.Method == HttpMethod.Post);
        }
    }

    [DatabaseFact]
    public async Task A_plan_block_becomes_one_proposal_that_is_approved_once()
    {
        var (database, factory, client, ai, calendar) = await ConnectedAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            using (var task = await client.PostAsync(
                       "/api/tasks",
                       new StringContent("""{"title":"Write the report"}""", Encoding.UTF8, "application/json")))
            {
                Assert.Equal(HttpStatusCode.Created, task.StatusCode);
            }

            // Tomorrow: its 09:00 block is always in the future, whatever time the test runs at.
            var day = DateOnly.FromDateTime(DateTime.Today).AddDays(1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

            // The briefing read of the plan (an empty calendar), then the plan answer with one block.
            calendar.EnqueueForPath("/calendars/primary/events", HttpStatusCode.OK, "{\"items\":[]}");
            ai.Respond("""
                {"summary":"One focus block.","blocks":[{"taskRef":"T1","start":"09:00","end":"09:30","reason":"Deep work."}],"suggestions":[],"assumptions":[]}
                """);

            Guid planId;
            using (var planned = await client.PostAsync(
                       "/api/dashboard/plans",
                       new StringContent($$"""{"date":"{{day}}"}""", Encoding.UTF8, "application/json")))
            {
                Assert.Equal(HttpStatusCode.Created, planned.StatusCode);
                var plan = await JsonAsync(planned);
                planId = plan.GetProperty("id").GetGuid();
                var block = Assert.Single(plan.GetProperty("blocks").EnumerateArray());
                Assert.Equal(JsonValueKind.Null, block.GetProperty("proposalId").ValueKind);
                Assert.Equal(JsonValueKind.Null, block.GetProperty("proposalStatus").ValueKind);
            }

            // The proposal's conflict check reads the calendar once; nothing is inserted.
            calendar.EnqueueForPath("/calendars/primary/events", HttpStatusCode.OK, "{\"items\":[]}");
            Guid proposalId;
            using (var proposed = await client.PostAsync($"/api/dashboard/plans/{planId}/blocks/0/proposal", null))
            {
                Assert.Equal(HttpStatusCode.Created, proposed.StatusCode);
                var proposal = await JsonAsync(proposed);
                proposalId = proposal.GetProperty("id").GetGuid();
                Assert.Equal(
                    $"/api/calendar/proposals/{proposalId}",
                    proposed.Headers.GetValues("Location").Single());
                Assert.Equal("planner", proposal.GetProperty("source").GetString());
                Assert.Equal("Focus: Write the report", proposal.GetProperty("summary").GetString());
                Assert.Equal(
                    "Planned with the Personal Executive Agent daily plan.",
                    proposal.GetProperty("description").GetString());
            }

            // It is listed by the proposals list (which also checks conflicts).
            calendar.EnqueueForPath("/calendars/primary/events", HttpStatusCode.OK, "{\"items\":[]}");
            using (var listed = await client.GetAsync("/api/calendar/proposals"))
            {
                Assert.Equal(HttpStatusCode.OK, listed.StatusCode);
                var item = Assert.Single((await JsonAsync(listed)).EnumerateArray());
                Assert.Equal(proposalId, item.GetProperty("id").GetGuid());
                Assert.Equal("planner", item.GetProperty("source").GetString());
            }

            // Still nothing in the calendar: only reads.
            Assert.DoesNotContain(calendar.Requests, request => request.Method == HttpMethod.Post);

            // A second proposal for the same block is a 409 carrying the existing id.
            using (var second = await client.PostAsync($"/api/dashboard/plans/{planId}/blocks/0/proposal", null))
            {
                Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
                var problem = await JsonAsync(second);
                Assert.Equal("block_already_proposed", problem.GetProperty("code").GetString());
                Assert.Equal(proposalId, problem.GetProperty("proposalId").GetGuid());
            }

            // The existing approve flow is the only write: it inserts exactly one event.
            calendar.EnqueueForPath(
                "/calendars/primary/events",
                HttpStatusCode.OK,
                "{\"id\":\"" + proposalId.ToString("N") + "\",\"status\":\"confirmed\",\"summary\":\"Focus: Write the report\","
                + "\"start\":{\"dateTime\":\"2026-03-24T10:00:00Z\"},\"end\":{\"dateTime\":\"2026-03-24T11:00:00Z\"},\"htmlLink\":\"https://calendar.example.test/e\"}");
            using (var approved = await client.PostAsync($"/api/calendar/proposals/{proposalId}/approve", null))
            {
                Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
                Assert.Equal("created", (await JsonAsync(approved)).GetProperty("status").GetString(), ignoreCase: true);
            }

            Assert.Single(calendar.Requests, request => request.Method == HttpMethod.Post);

            // The plan's block now reports the proposal and the status the proposal service has.
            calendar.EnqueueForPath("/calendars/primary/events", HttpStatusCode.OK, "{\"items\":[]}");
            using (var read = await client.GetAsync($"/api/dashboard/plans/{planId}"))
            {
                Assert.Equal(HttpStatusCode.OK, read.StatusCode);
                var block = Assert.Single((await JsonAsync(read)).GetProperty("blocks").EnumerateArray());
                Assert.Equal(proposalId, block.GetProperty("proposalId").GetGuid());
                Assert.Equal("created", block.GetProperty("proposalStatus").GetString(), ignoreCase: true);
            }
        }
    }

    [DatabaseFact]
    public async Task Two_proposals_for_the_same_block_leave_exactly_one_row_and_the_loser_leaves_no_unlinked_row()
    {
        var (database, factory, client, ai, calendar) = await ConnectedAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            using (var task = await client.PostAsync(
                       "/api/tasks",
                       new StringContent("""{"title":"Write the report"}""", Encoding.UTF8, "application/json")))
            {
                Assert.Equal(HttpStatusCode.Created, task.StatusCode);
            }

            var day = DateOnly.FromDateTime(DateTime.Today).AddDays(1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            calendar.EnqueueForPath("/calendars/primary/events", HttpStatusCode.OK, "{\"items\":[]}");
            ai.Respond("""
                {"summary":"One focus block.","blocks":[{"taskRef":"T1","start":"09:00","end":"09:30","reason":"Deep work."}],"suggestions":[],"assumptions":[]}
                """);

            Guid planId;
            using (var planned = await client.PostAsync(
                       "/api/dashboard/plans",
                       new StringContent($$"""{"date":"{{day}}"}""", Encoding.UTF8, "application/json")))
            {
                Assert.Equal(HttpStatusCode.Created, planned.StatusCode);
                planId = (await JsonAsync(planned)).GetProperty("id").GetGuid();
            }

            // The first proposal wins the source ref.
            calendar.EnqueueForPath("/calendars/primary/events", HttpStatusCode.OK, "{\"items\":[]}");
            using (var first = await client.PostAsync($"/api/dashboard/plans/{planId}/blocks/0/proposal", null))
            {
                Assert.Equal(HttpStatusCode.Created, first.StatusCode);
            }

            var sourceRef = $"plan:{planId:N}:0";

            // The second one inserts after the first (a race's loser, whose existence check ran
            // before the winner's insert): the unique index rejects the whole insert.
            using (var scope = factory.Services.CreateScope())
            {
                var proposals = scope.ServiceProvider.GetRequiredService<ICalendarProposalService>();
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var request = new CalendarProposalRequest
                {
                    Summary = "Focus: the loser",
                    Description = "Planned with the Personal Executive Agent daily plan.",
                    Start = new DateTimeOffset(DateTimeOffset.UtcNow.AddDays(1).Date.AddHours(12), TimeSpan.Zero),
                    End = new DateTimeOffset(DateTimeOffset.UtcNow.AddDays(1).Date.AddHours(12).AddMinutes(30), TimeSpan.Zero),
                };

                // The winner's row is already stored; this call skips the service's existence check
                // (as the losing request of a race did, having read before the winner inserted).
                Assert.NotNull(await dbContext.CalendarEventProposals.AsNoTracking().FirstOrDefaultAsync(row => row.SourceRef == sourceRef));

                var rowsBefore = await dbContext.CalendarEventProposals.CountAsync();
                await Assert.ThrowsAsync<UniqueConstraintViolationException>(() =>
                    proposals.CreateAsync(request, CalendarProposalSources.Planner, CancellationToken.None, sourceRef: sourceRef));

                // One row for the ref, and the failing call did not add an unlinked row.
                var rowsAfter = await dbContext.CalendarEventProposals.AsNoTracking().ToListAsync();
                Assert.Equal(rowsBefore, rowsAfter.Count);
                Assert.Single(rowsAfter, row => row.SourceRef == sourceRef);

                // The rejected row is detached: a later save in the same scope is not broken by it.
                dbContext.AuditLogEntries.Add(new AuditLogEntry
                {
                    Id = Guid.NewGuid(),
                    OccurredAtUtc = DateTimeOffset.UtcNow,
                    Actor = "test",
                    Action = "test.after_rejected_insert",
                    Target = "test",
                    Outcome = "recorded",
                });
                await dbContext.SaveChangesAsync();
            }
        }
    }

    [DatabaseFact]
    public async Task A_past_date_and_a_bad_date_are_400_with_the_date_error()
    {
        var (database, factory, client, _, _) = await ConnectedAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            foreach (var date in new[] { "2000-01-01", "31.12.2026" })
            {
                using var response = await client.PostAsync(
                    "/api/dashboard/plans",
                    new StringContent($$"""{"date":"{{date}}"}""", Encoding.UTF8, "application/json"));

                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                Assert.True((await JsonAsync(response)).GetProperty("errors").TryGetProperty("date", out _));
            }
        }
    }

    [DatabaseFact]
    public async Task The_latest_plan_is_404_before_any_plan_and_the_new_endpoints_are_in_swagger()
    {
        var (database, factory, client, _, _) = await ConnectedAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            using (var missing = await client.GetAsync("/api/dashboard/plans/latest"))
            {
                Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
            }

            var paths = JsonDocument.Parse(await client.GetStringAsync("/swagger/v1/swagger.json")).RootElement.GetProperty("paths");
            Assert.True(paths.TryGetProperty("/api/dashboard/plans", out var plans));
            Assert.True(plans.TryGetProperty("post", out _));
            Assert.True(paths.TryGetProperty("/api/dashboard/plans/latest", out _));
            Assert.True(paths.TryGetProperty("/api/dashboard/plans/{id}", out _));
            Assert.True(paths.TryGetProperty("/api/dashboard/suggestions/{id}/approve", out _));
            Assert.True(paths.TryGetProperty("/api/dashboard/suggestions/{id}/reject", out _));
            Assert.True(paths.TryGetProperty("/api/dashboard/plans/{planId}/blocks/{index}/proposal", out var blockProposal));
            Assert.True(blockProposal.TryGetProperty("post", out _));
        }
    }
}
