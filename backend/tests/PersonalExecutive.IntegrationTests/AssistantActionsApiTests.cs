using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalExecutive.Application.Assistant;
using PersonalExecutive.Infrastructure.Persistence;
using PersonalExecutive.IntegrationTests.Infrastructure;

namespace PersonalExecutive.IntegrationTests;

/// <summary>
/// End-to-end tests of the assistant tools, actions and approvals through the HTTP API against a
/// throwaway PostgreSQL database. The AI provider is the scripted <see cref="FakeAiProvider"/>:
/// no network call is made. They skip without <c>TEST_DATABASE_CONNECTION</c>.
/// </summary>
public sealed class AssistantActionsApiTests
{
    private static async Task<(TestDatabase Database, ApiFactory Factory, HttpClient Client, FakeAiProvider Ai)> CreateAsync()
    {
        var database = await TestDatabase.CreateAsync();
        var ai = new FakeAiProvider();
        var factory = new ApiFactory(database.ConnectionString, migrateOnStartup: true) { AiProvider = ai };
        var client = factory.CreateClient();
        return (database, factory, client, ai);
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(
        HttpClient client,
        HttpMethod method,
        string path,
        string? json = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(request);
        var content = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, content.Length == 0 ? default : JsonDocument.Parse(content).RootElement.Clone());
    }

    private static async Task<JsonElement> SendOkAsync(HttpClient client, HttpMethod method, string path, string? json = null)
    {
        var (status, body) = await SendAsync(client, method, path, json);
        Assert.True(status is HttpStatusCode.OK or HttpStatusCode.Created or HttpStatusCode.NoContent, $"{method} {path} returned {status}: {body}");
        return body;
    }

    private static async Task<Guid> CreateConversationAsync(HttpClient client) =>
        (await SendOkAsync(client, HttpMethod.Post, "/api/assistant/conversations")).GetProperty("id").GetGuid();

    private static Task<JsonElement> SendMessageAsync(HttpClient client, Guid conversationId, string content) =>
        SendOkAsync(
            client,
            HttpMethod.Post,
            $"/api/assistant/conversations/{conversationId}/messages",
            JsonSerializer.Serialize(new { content }));

    private static async Task<Guid> CreateTaskAsync(HttpClient client, string title) =>
        (await SendOkAsync(client, HttpMethod.Post, "/api/tasks", JsonSerializer.Serialize(new { title }))).GetProperty("id").GetGuid();

    private static async Task<JsonElement[]> ListTasksAsync(HttpClient client) =>
        (await SendOkAsync(client, HttpMethod.Get, "/api/tasks"))
            .GetProperty("items")
            .EnumerateArray()
            .ToArray();

    private static async Task<JsonElement[]> ListActionsAsync(HttpClient client, Guid conversationId) =>
        (await SendOkAsync(client, HttpMethod.Get, $"/api/assistant/conversations/{conversationId}/actions"))
            .EnumerateArray()
            .ToArray();

    private static string CreateTaskArguments(string title) =>
        JsonSerializer.Serialize(new
        {
            title,
            description = (string?)null,
            priority = (string?)null,
            status = (string?)null,
            dueDate = (string?)null,
            categoryName = (string?)null,
        });

    [DatabaseFact]
    public async Task Chat_create_a_task_creates_it_and_records_an_executed_action()
    {
        var (database, factory, client, ai) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            var conversationId = await CreateConversationAsync(client);
            ai.RespondWithToolCalls(new AiToolCall("call_1", "create_task", CreateTaskArguments("Buy milk")));
            ai.Respond("I created the task.");

            var turn = await SendMessageAsync(client, conversationId, "Create a task to buy milk");

            Assert.Equal("I created the task.", turn.GetProperty("assistantMessage").GetProperty("content").GetString());
            var tasks = await ListTasksAsync(client);
            var task = Assert.Single(tasks);
            Assert.Equal("Buy milk", task.GetProperty("title").GetString());

            var action = Assert.Single(turn.GetProperty("actions").EnumerateArray());
            Assert.Equal("Executed", action.GetProperty("status").GetString(), ignoreCase: true);
            Assert.Equal("create_task", action.GetProperty("toolName").GetString());
            Assert.Equal("Write", action.GetProperty("risk").GetString(), ignoreCase: true);

            // The provider got the tool result paired with the call, then the tools were offered.
            var secondRequest = ai.Requests[1];
            Assert.Equal(10, secondRequest.Tools.Count);
            Assert.Contains(secondRequest.Messages, message => message.Role == AiRole.Tool && message.ToolCallId == "call_1");

            // The conversation detail lists the action too, and the audit trail has the write.
            var detail = await SendOkAsync(client, HttpMethod.Get, $"/api/assistant/conversations/{conversationId}");
            Assert.Single(detail.GetProperty("actions").EnumerateArray());
            Assert.Equal(1, await CountAuditEntriesAsync(factory));
        }
    }

    [DatabaseFact]
    public async Task Delete_task_waits_for_approval_then_deletes_and_audits_and_a_second_approve_is_409()
    {
        var (database, factory, client, ai) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            var taskId = await CreateTaskAsync(client, "Delete me");
            var conversationId = await CreateConversationAsync(client);
            ai.RespondWithToolCalls(new AiToolCall("call_1", "delete_task", JsonSerializer.Serialize(new { id = taskId })));
            ai.Respond("It is waiting for your approval.");

            var turn = await SendMessageAsync(client, conversationId, "Delete that task");
            var action = Assert.Single(turn.GetProperty("actions").EnumerateArray());
            var actionId = action.GetProperty("id").GetGuid();
            Assert.Equal("PendingApproval", action.GetProperty("status").GetString(), ignoreCase: true);

            // Nothing ran: the task still exists.
            Assert.Single(await ListTasksAsync(client));
            Assert.Equal(0, await CountAuditEntriesAsync(factory));

            var approved = await SendOkAsync(client, HttpMethod.Post, $"/api/assistant/actions/{actionId}/approve");
            Assert.Equal("ApprovedExecuted", approved.GetProperty("status").GetString(), ignoreCase: true);
            Assert.Empty(await ListTasksAsync(client));
            Assert.Equal(1, await CountAuditEntriesAsync(factory));

            // Single use: a second approve is a 409 problem details.
            var (secondStatus, second) = await SendAsync(client, HttpMethod.Post, $"/api/assistant/actions/{actionId}/approve");
            Assert.Equal(HttpStatusCode.Conflict, secondStatus);
            Assert.Equal(409, second.GetProperty("status").GetInt32());
        }
    }

    [DatabaseFact]
    public async Task Reject_leaves_the_task_and_records_the_rejection()
    {
        var (database, factory, client, ai) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            var taskId = await CreateTaskAsync(client, "Keep me");
            var conversationId = await CreateConversationAsync(client);
            ai.RespondWithToolCalls(new AiToolCall("call_1", "delete_task", JsonSerializer.Serialize(new { id = taskId })));
            ai.Respond("Waiting for approval.");

            var action = Assert.Single((await SendMessageAsync(client, conversationId, "Delete it")).GetProperty("actions").EnumerateArray());
            var actionId = action.GetProperty("id").GetGuid();

            var rejected = await SendOkAsync(client, HttpMethod.Post, $"/api/assistant/actions/{actionId}/reject");
            Assert.Equal("Rejected", rejected.GetProperty("status").GetString(), ignoreCase: true);
            Assert.Single(await ListTasksAsync(client));

            // An approve after a reject is a 409 and executes nothing.
            var (status, _) = await SendAsync(client, HttpMethod.Post, $"/api/assistant/actions/{actionId}/approve");
            Assert.Equal(HttpStatusCode.Conflict, status);
            Assert.Single(await ListTasksAsync(client));

            // The model learns the outcome on the next message through the context note.
            ai.Respond("Understood.");
            await SendMessageAsync(client, conversationId, "What happened?");
            var note = ai.Requests[^1].Messages.First(message => message.Role == AiRole.System && message.Content!.Contains("Recent action outcomes", StringComparison.Ordinal));
            Assert.Contains("rejected by the user", note.Content, StringComparison.Ordinal);
        }
    }

    [DatabaseFact]
    public async Task Two_parallel_approves_execute_the_tool_exactly_once()
    {
        var (database, factory, client, ai) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            var taskId = await CreateTaskAsync(client, "Delete once");
            var conversationId = await CreateConversationAsync(client);
            ai.RespondWithToolCalls(new AiToolCall("call_1", "delete_task", JsonSerializer.Serialize(new { id = taskId })));
            ai.Respond("Waiting for approval.");

            var actionId = Assert.Single((await SendMessageAsync(client, conversationId, "Delete it")).GetProperty("actions").EnumerateArray())
                .GetProperty("id").GetGuid();

            var first = SendAsync(client, HttpMethod.Post, $"/api/assistant/actions/{actionId}/approve");
            var second = SendAsync(client, HttpMethod.Post, $"/api/assistant/actions/{actionId}/approve");
            var results = await Task.WhenAll(first, second);

            Assert.Single(results, result => result.Status == HttpStatusCode.OK);
            Assert.Single(results, result => result.Status == HttpStatusCode.Conflict);

            // Exactly one execution: one audit entry, and the action kept its approved result.
            Assert.Equal(1, await CountAuditEntriesAsync(factory));
            var actions = await ListActionsAsync(client, conversationId);
            Assert.Equal("ApprovedExecuted", actions[0].GetProperty("status").GetString(), ignoreCase: true);
        }
    }

    [DatabaseFact]
    public async Task Approving_after_the_task_was_deleted_elsewhere_fails_the_approval_with_sanitized_errors()
    {
        var (database, factory, client, ai) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            var taskId = await CreateTaskAsync(client, "Gone soon");
            var conversationId = await CreateConversationAsync(client);
            ai.RespondWithToolCalls(new AiToolCall("call_1", "delete_task", JsonSerializer.Serialize(new { id = taskId })));
            ai.Respond("Waiting for approval.");

            var actionId = Assert.Single((await SendMessageAsync(client, conversationId, "Delete it")).GetProperty("actions").EnumerateArray())
                .GetProperty("id").GetGuid();

            // The user deletes the task through the normal API while the action waits.
            using (var deleted = await client.DeleteAsync($"/api/tasks/{taskId}"))
            {
                Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
            }

            var approved = await SendOkAsync(client, HttpMethod.Post, $"/api/assistant/actions/{actionId}/approve");

            Assert.Equal("ApprovalFailed", approved.GetProperty("status").GetString(), ignoreCase: true);
            var result = approved.GetProperty("result");
            Assert.Contains("No task with id", result.GetProperty("message").GetString(), StringComparison.Ordinal);
            Assert.Equal(0, await CountAuditEntriesAsync(factory));
        }
    }

    [DatabaseFact]
    public async Task An_invalid_tool_call_fails_the_action_and_the_turn_continues()
    {
        var (database, factory, client, ai) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            var conversationId = await CreateConversationAsync(client);
            ai.RespondWithToolCalls(new AiToolCall("call_1", "create_task", """{"title": 5, "priority": "nope"}"""));
            ai.Respond("I could not do it.");

            var turn = await SendMessageAsync(client, conversationId, "Create a broken task");

            Assert.Equal("I could not do it.", turn.GetProperty("assistantMessage").GetProperty("content").GetString());
            var action = Assert.Single(turn.GetProperty("actions").EnumerateArray());
            Assert.Equal("Failed", action.GetProperty("status").GetString(), ignoreCase: true);
            var errors = action.GetProperty("errors");
            Assert.True(errors.TryGetProperty("title", out _), "the title type error is reported");
            Assert.True(errors.TryGetProperty("priority", out _), "the priority error is reported too");
            Assert.Empty(await ListTasksAsync(client));
        }
    }

    [DatabaseFact]
    public async Task Action_endpoints_return_404_for_unknown_ids()
    {
        var (database, factory, client, _) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            var missing = Guid.NewGuid();

            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Post, $"/api/assistant/actions/{missing}/approve")).Status);
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Post, $"/api/assistant/actions/{missing}/reject")).Status);
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Get, $"/api/assistant/conversations/{missing}/actions")).Status);
        }
    }

    [DatabaseFact]
    public async Task Swagger_contains_the_action_endpoints()
    {
        var (database, factory, client, _) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            var paths = JsonDocument.Parse(await client.GetStringAsync("/swagger/v1/swagger.json")).RootElement.GetProperty("paths");

            Assert.True(paths.TryGetProperty("/api/assistant/conversations/{id}/actions", out _));
            Assert.True(paths.TryGetProperty("/api/assistant/actions/{id}/approve", out _));
            Assert.True(paths.TryGetProperty("/api/assistant/actions/{id}/reject", out _));
        }
    }

    private static async Task<int> CountAuditEntriesAsync(ApiFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await dbContext.AuditLogEntries.CountAsync();
    }
}
