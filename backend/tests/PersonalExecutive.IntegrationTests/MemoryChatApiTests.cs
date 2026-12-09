using System.Net;
using System.Text;
using System.Text.Json;
using PersonalExecutive.Application.Assistant;
using PersonalExecutive.Application.Memory;
using PersonalExecutive.IntegrationTests.Infrastructure;

namespace PersonalExecutive.IntegrationTests;

/// <summary>
/// The <c>remember</c> tool through the chat API against a throwaway database (D-015): the model
/// calls it, nothing is saved before the approval, the approval saves the note with the assistant
/// source, and the next chat request's system prompt contains it. The AI provider is the scripted
/// <see cref="FakeAiProvider"/>: no network call is made. Skips without <c>TEST_DATABASE_CONNECTION</c>.
/// </summary>
public sealed class MemoryChatApiTests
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

    [DatabaseFact]
    public async Task A_remember_call_is_pending_saves_nothing_until_approved_and_reaches_the_next_chat_prompt()
    {
        var (database, factory, client, ai) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            var conversationId = (await SendOkAsync(client, HttpMethod.Post, "/api/assistant/conversations")).GetProperty("id").GetGuid();

            ai.RespondWithToolCalls(new AiToolCall(
                "call_1",
                "remember",
                """{"category":"preference","text":"I prefer deep work before noon"}"""));
            ai.Respond("I asked you to approve saving that note.");

            var turn = await SendOkAsync(
                client,
                HttpMethod.Post,
                $"/api/assistant/conversations/{conversationId}/messages",
                JsonSerializer.Serialize(new { content = "Remember that I prefer deep work before noon" }));

            var action = Assert.Single(turn.GetProperty("actions").EnumerateArray());
            var actionId = action.GetProperty("id").GetGuid();
            Assert.Equal("PendingApproval", action.GetProperty("status").GetString(), ignoreCase: true);
            Assert.Equal("remember", action.GetProperty("toolName").GetString());

            // Nothing exists yet: a pending action is not a write.
            Assert.Empty((await SendOkAsync(client, HttpMethod.Get, "/api/memory")).EnumerateArray());

            // Approve: the tool runs with the stored arguments and creates the note.
            var approved = await SendOkAsync(client, HttpMethod.Post, $"/api/assistant/actions/{actionId}/approve");
            Assert.Equal("ApprovedExecuted", approved.GetProperty("status").GetString(), ignoreCase: true);

            var saved = Assert.Single((await SendOkAsync(client, HttpMethod.Get, "/api/memory")).EnumerateArray());
            Assert.Equal("I prefer deep work before noon", saved.GetProperty("text").GetString());
            Assert.Equal("assistant", saved.GetProperty("source").GetString());

            // The next chat request carries the note in its system prompt.
            ai.Respond("Sure.");
            await SendOkAsync(
                client,
                HttpMethod.Post,
                $"/api/assistant/conversations/{conversationId}/messages",
                JsonSerializer.Serialize(new { content = "What do you know about me?" }));

            var system = ai.Requests[^1].Messages.First(message => message.Role == AiRole.System);
            Assert.Contains(MemoryPromptBlock.DataSentence, system.Content, StringComparison.Ordinal);
            Assert.Contains("I prefer deep work before noon", system.Content, StringComparison.Ordinal);
        }
    }

    [DatabaseFact]
    public async Task A_remember_call_with_a_secret_is_failed_and_creates_nothing()
    {
        var (database, factory, client, ai) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            var conversationId = (await SendOkAsync(client, HttpMethod.Post, "/api/assistant/conversations")).GetProperty("id").GetGuid();

            ai.RespondWithToolCalls(new AiToolCall("call_1", "remember", """{"category":"other","text":"my key sk-abcdefghijklmnopqrstuvwx"}"""));
            ai.Respond("I could not save that.");

            var turn = await SendOkAsync(
                client,
                HttpMethod.Post,
                $"/api/assistant/conversations/{conversationId}/messages",
                JsonSerializer.Serialize(new { content = "Remember my key" }));

            var action = Assert.Single(turn.GetProperty("actions").EnumerateArray());
            Assert.Equal("Failed", action.GetProperty("status").GetString(), ignoreCase: true);
            Assert.True(action.GetProperty("errors").TryGetProperty("text", out _));
            Assert.Empty((await SendOkAsync(client, HttpMethod.Get, "/api/memory")).EnumerateArray());
        }
    }
}
