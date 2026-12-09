using System.Net;
using System.Text;
using System.Text.Json;
using PersonalExecutive.Application.Assistant;
using PersonalExecutive.IntegrationTests.Infrastructure;

namespace PersonalExecutive.IntegrationTests;

/// <summary>
/// End-to-end tests of the Assistant module through the HTTP API against a throwaway database.
/// The AI provider is always the scripted <see cref="FakeAiProvider"/>: no network call is made.
/// They skip without <c>TEST_DATABASE_CONNECTION</c>.
/// </summary>
public sealed class AssistantApiTests
{
    private static async Task<(TestDatabase Database, ApiFactory Factory, HttpClient Client, FakeAiProvider Ai)> CreateAsync()
    {
        var database = await TestDatabase.CreateAsync();
        var ai = new FakeAiProvider();
        var factory = new ApiFactory(database.ConnectionString, migrateOnStartup: true) { AiProvider = ai };
        var client = factory.CreateClient();
        return (database, factory, client, ai);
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
        var content = await response.Content.ReadAsStringAsync();
        return content.Length == 0 ? default : JsonDocument.Parse(content).RootElement.Clone();
    }

    private static async Task<JsonElement> CreateConversationAsync(HttpClient client, string? json = null) =>
        await SendJsonAsync(client, HttpMethod.Post, "/api/assistant/conversations", json);

    private static async Task<JsonElement> SendMessageAsync(HttpClient client, Guid conversationId, string content) =>
        await SendJsonAsync(
            client,
            HttpMethod.Post,
            $"/api/assistant/conversations/{conversationId}/messages",
            JsonSerializer.Serialize(new { content }));

    [DatabaseFact]
    public async Task Conversation_lifecycle_send_read_back_list_and_delete_cascade()
    {
        var (database, factory, client, ai) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            var created = await CreateConversationAsync(client);
            var id = created.GetProperty("id").GetGuid();
            Assert.Equal("New conversation", created.GetProperty("title").GetString());
            Assert.Empty(created.GetProperty("messages").EnumerateArray());

            ai.Respond("The first answer.");
            var firstTurn = await SendMessageAsync(client, id, "  What is on my plate?  ");
            Assert.Equal("What is on my plate?", firstTurn.GetProperty("userMessage").GetProperty("content").GetString());
            Assert.Equal(1, firstTurn.GetProperty("userMessage").GetProperty("sequence").GetInt32());
            Assert.Equal("The first answer.", firstTurn.GetProperty("assistantMessage").GetProperty("content").GetString());
            Assert.Equal(2, firstTurn.GetProperty("assistantMessage").GetProperty("sequence").GetInt32());

            ai.Respond("The second answer.");
            await SendMessageAsync(client, id, "And tomorrow?");

            // Read back: the title comes from the first message and the messages are in order.
            var detail = await SendJsonAsync(client, HttpMethod.Get, $"/api/assistant/conversations/{id}");
            Assert.Equal("What is on my plate?", detail.GetProperty("title").GetString());
            var messages = detail.GetProperty("messages").EnumerateArray().ToArray();
            Assert.Equal(4, messages.Length);
            Assert.Equal(
                new[] { "user", "assistant", "user", "assistant" },
                messages.Select(message => message.GetProperty("role").GetString()!).ToArray());
            Assert.Equal(
                [1, 2, 3, 4],
                messages.Select(message => message.GetProperty("sequence").GetInt32()).ToArray());

            // The provider saw a system prompt with the date context and the history so far.
            var lastRequest = ai.Requests[^1];
            Assert.Equal(AiRole.System, lastRequest.Messages[0].Role);
            Assert.Contains(DateTime.Today.ToString("yyyy-MM-dd"), lastRequest.Messages[0].Content, StringComparison.Ordinal);
            Assert.Equal(4, lastRequest.Messages.Count);

            // A second conversation, then the list is most recent first.
            var second = await CreateConversationAsync(client, """{ "title": "Planning" }""");
            var list = await SendJsonAsync(client, HttpMethod.Get, "/api/assistant/conversations");
            var summaries = list.EnumerateArray().ToArray();
            Assert.Equal(2, summaries.Length);
            Assert.Equal("Planning", summaries[0].GetProperty("title").GetString());
            Assert.Equal(id, summaries[1].GetProperty("id").GetGuid());

            // Delete cascades to the messages (the FK is ON DELETE CASCADE).
            using (var deleted = await client.DeleteAsync($"/api/assistant/conversations/{id}"))
            {
                Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
            }

            using (var missing = await client.GetAsync($"/api/assistant/conversations/{id}"))
            {
                Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
                Assert.Equal("application/problem+json", missing.Content.Headers.ContentType?.MediaType);
            }

            using (var missingDelete = await client.DeleteAsync($"/api/assistant/conversations/{id}"))
            {
                Assert.Equal(HttpStatusCode.NotFound, missingDelete.StatusCode);
            }

            Assert.NotEqual(Guid.Empty, second.GetProperty("id").GetGuid());
        }
    }

    [DatabaseFact]
    public async Task A_provider_failure_keeps_the_user_message_stores_no_reply_and_maps_the_problem()
    {
        var (database, factory, client, ai) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            var id = (await CreateConversationAsync(client)).GetProperty("id").GetGuid();
            ai.Fail(AiProviderFailureKind.InvalidKey);

            using (var response = await client.PostAsync(
                $"/api/assistant/conversations/{id}/messages",
                new StringContent("""{ "content": "Hello?" }""", Encoding.UTF8, "application/json")))
            {
                Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
                Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
                var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
                Assert.Equal(502, problem.GetProperty("status").GetInt32());
                Assert.Contains("rejected the API key", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
            }

            // Only the user message is stored, so the turn can be retried.
            var detail = await SendJsonAsync(client, HttpMethod.Get, $"/api/assistant/conversations/{id}");
            var messages = detail.GetProperty("messages").EnumerateArray().ToArray();
            var stored = Assert.Single(messages);
            Assert.Equal("user", stored.GetProperty("role").GetString());
            Assert.Equal("Hello?", stored.GetProperty("content").GetString());

            ai.Respond("Back again.");
            var retried = await SendMessageAsync(client, id, "Hello again");
            Assert.Equal("Back again.", retried.GetProperty("assistantMessage").GetProperty("content").GetString());
        }
    }

    [DatabaseFact]
    public async Task Not_configured_maps_to_503_and_status_reports_it()
    {
        var (database, factory, client, ai) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            ai.Status = new AiProviderStatus(false, "subq-savant-1.4", "The AI assistant is not configured: Ai:ApiKey is missing.");

            var status = await SendJsonAsync(client, HttpMethod.Get, "/api/assistant/status");
            Assert.False(status.GetProperty("configured").GetBoolean());
            Assert.Equal("subq-savant-1.4", status.GetProperty("model").GetString());
            Assert.Contains("ApiKey", status.GetProperty("reason").GetString(), StringComparison.Ordinal);

            var id = (await CreateConversationAsync(client)).GetProperty("id").GetGuid();
            ai.Fail(AiProviderFailureKind.NotConfigured);

            using var response = await client.PostAsync(
                $"/api/assistant/conversations/{id}/messages",
                new StringContent("""{ "content": "Hello?" }""", Encoding.UTF8, "application/json"));

            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
            Assert.Equal(503, problem.GetProperty("status").GetInt32());
            Assert.Contains("not configured", problem.GetProperty("detail").GetString(), StringComparison.OrdinalIgnoreCase);
        }
    }

    [DatabaseFact]
    public async Task Status_reports_configured_with_the_model()
    {
        var (database, factory, client, _) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            var status = await SendJsonAsync(client, HttpMethod.Get, "/api/assistant/status");

            Assert.True(status.GetProperty("configured").GetBoolean());
            Assert.Equal("subq-savant-1.4", status.GetProperty("model").GetString());
            Assert.Equal(JsonValueKind.Null, status.GetProperty("reason").ValueKind);
        }
    }

    [DatabaseFact]
    public async Task An_unknown_tool_fails_its_action_and_the_turn_continues_to_a_text_reply()
    {
        // Replaces the S2-01 "no tools yet" test: since S2-02 the assistant has tools, so a tool call
        // is executed; an unknown tool name must fail cleanly (no 500) and the model gets a reply.
        var (database, factory, client, ai) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            var id = (await CreateConversationAsync(client)).GetProperty("id").GetGuid();
            ai.RespondWithToolCalls(new AiToolCall("call_1", "launch_rocket", """{"target":"moon"}"""));
            ai.Respond("I cannot do that.");

            var turn = await SendMessageAsync(client, id, "Launch a rocket");

            Assert.Equal("I cannot do that.", turn.GetProperty("assistantMessage").GetProperty("content").GetString());
            var action = Assert.Single(turn.GetProperty("actions").EnumerateArray());
            Assert.Equal("Failed", action.GetProperty("status").GetString(), ignoreCase: true);

            // The second provider call saw the failed tool result, paired with its call id.
            var toolMessage = Assert.Single(ai.Requests[1].Messages, message => message.ToolCallId == "call_1");
            Assert.Contains("failed", toolMessage.Content, StringComparison.Ordinal);
        }
    }

    [DatabaseFact]
    public async Task Validation_reports_every_error_at_once_and_404s_are_problem_details()
    {
        var (database, factory, client, _) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            var id = (await CreateConversationAsync(client)).GetProperty("id").GetGuid();

            // Empty content and a wrong JSON type of the title field of a different request.
            using (var response = await client.PostAsync(
                $"/api/assistant/conversations/{id}/messages",
                new StringContent("""{ "content": "   " }""", Encoding.UTF8, "application/json")))
            {
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                var errors = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("errors");
                Assert.Equal("Message content is required.", errors.GetProperty("content")[0].GetString());
            }

            using (var response = await client.PostAsync(
                $"/api/assistant/conversations/{id}/messages",
                new StringContent("""{ "content": 5 }""", Encoding.UTF8, "application/json")))
            {
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                var errors = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("errors");
                Assert.Equal("content must be a string.", errors.GetProperty("content")[0].GetString());
            }

            using (var response = await client.PostAsync(
                "/api/assistant/conversations",
                new StringContent("""{ "title": 5 }""", Encoding.UTF8, "application/json")))
            {
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                var errors = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("errors");
                Assert.Equal("title must be a string.", errors.GetProperty("title")[0].GetString());
            }

            using (var response = await client.PostAsync(
                "/api/assistant/conversations",
                new StringContent("{ not json", Encoding.UTF8, "application/json")))
            {
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                var errors = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("errors");
                Assert.True(errors.TryGetProperty("body", out _));
            }

            using (var response = await client.PostAsync(
                $"/api/assistant/conversations/{Guid.NewGuid()}/messages",
                new StringContent("""{ "content": "Hi" }""", Encoding.UTF8, "application/json")))
            {
                Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
                Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            }
        }
    }

    [DatabaseFact]
    public async Task Creating_a_conversation_accepts_an_empty_body_and_returns_201_with_a_location()
    {
        var (database, factory, client, _) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            using var response = await client.PostAsync("/api/assistant/conversations", content: null);

            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
            Assert.Equal($"/api/assistant/conversations/{body.GetProperty("id").GetGuid()}", response.Headers.Location?.ToString());
        }
    }

    [DatabaseFact]
    public async Task Swagger_document_contains_the_assistant_endpoints()
    {
        var (database, factory, client, _) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            var document = JsonDocument.Parse(await client.GetStringAsync("/swagger/v1/swagger.json")).RootElement;
            var paths = document.GetProperty("paths");

            Assert.True(paths.TryGetProperty("/api/assistant/status", out _));
            Assert.True(paths.TryGetProperty("/api/assistant/conversations", out _));
            Assert.True(paths.TryGetProperty("/api/assistant/conversations/{id}", out _));
            Assert.True(paths.TryGetProperty("/api/assistant/conversations/{id}/messages", out _));
        }
    }
}
