using System.Net;
using System.Text;
using System.Text.Json;
using PersonalExecutive.Application.Assistant;
using PersonalExecutive.IntegrationTests.Infrastructure;

namespace PersonalExecutive.IntegrationTests;

/// <summary>
/// The email AI and draft endpoints through the HTTP API. The AI provider is always the scripted
/// <see cref="FakeAiProvider"/> and Gmail is the fake client (or a stub handler in live mode), so
/// nothing here reaches the network.
/// <para>
/// The action-item proposal stores nothing, so those tests need no database. Every other test
/// (summary storage, accept, drafts) writes, so it is a <see cref="DatabaseFact"/> that skips
/// without <c>TEST_DATABASE_CONNECTION</c>.
/// </para>
/// </summary>
public sealed class EmailAiApiTests
{
    /// <summary>A synthetic message of the fake Gmail client.</summary>
    private const string FakeMessageId = "a1b2c3d4e5f60001";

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

    // ------------------------------------------------------------------ no database needed

    [Fact]
    public async Task Action_items_are_proposed_without_creating_anything_and_the_call_has_no_tools()
    {
        var ai = new FakeAiProvider().Respond("""{"items":[{"title":"Reply to Jane","dueDate":"2026-12-10"}]}""");
        await using var factory = new ApiFactory(ApiFactory.UnreachableConnectionString) { AiProvider = ai };
        using var client = factory.CreateClient();

        using var response = await client.PostAsync($"/api/gmail/messages/{FakeMessageId}/action-items", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await JsonAsync(response);
        Assert.Equal("fake", body.GetProperty("mode").GetString());
        var item = Assert.Single(body.GetProperty("items").EnumerateArray());
        Assert.Equal("Reply to Jane", item.GetProperty("title").GetString());
        Assert.Equal("2026-12-10", item.GetProperty("dueDate").GetString());

        var request = Assert.Single(ai.Requests);
        Assert.Empty(request.Tools);
    }

    [Fact]
    public async Task An_unreadable_action_item_answer_is_502()
    {
        var ai = new FakeAiProvider().Respond("I think you should reply to Jane.");
        await using var factory = new ApiFactory(ApiFactory.UnreachableConnectionString) { AiProvider = ai };
        using var client = factory.CreateClient();

        using var response = await client.PostAsync($"/api/gmail/messages/{FakeMessageId}/action-items", null);

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        var body = await JsonAsync(response);
        Assert.Equal("The AI answer could not be read", body.GetProperty("title").GetString());
    }

    [Theory]
    [InlineData(AiProviderFailureKind.NotConfigured, HttpStatusCode.ServiceUnavailable)]
    [InlineData(AiProviderFailureKind.InvalidKey, HttpStatusCode.BadGateway)]
    [InlineData(AiProviderFailureKind.Unavailable, HttpStatusCode.ServiceUnavailable)]
    public async Task A_provider_failure_is_mapped_like_the_assistant(AiProviderFailureKind kind, HttpStatusCode expected)
    {
        var ai = new FakeAiProvider().Fail(kind);
        await using var factory = new ApiFactory(ApiFactory.UnreachableConnectionString) { AiProvider = ai };
        using var client = factory.CreateClient();

        using var response = await client.PostAsync($"/api/gmail/messages/{FakeMessageId}/action-items", null);

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task A_bad_message_id_is_400_before_any_ai_call()
    {
        var ai = new FakeAiProvider();
        await using var factory = new ApiFactory(ApiFactory.UnreachableConnectionString) { AiProvider = ai };
        using var client = factory.CreateClient();

        using var response = await client.PostAsync("/api/gmail/messages/bad-id!/action-items", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(ai.Requests);
    }

    // ------------------------------------------------------------------ database-dependent

    private static async Task<(TestDatabase Database, ApiFactory Factory, HttpClient Client, FakeAiProvider Ai)> CreateAsync()
    {
        var database = await TestDatabase.CreateAsync();
        var ai = new FakeAiProvider();
        var factory = new ApiFactory(database.ConnectionString, migrateOnStartup: true) { AiProvider = ai };
        return (database, factory, factory.CreateClient(), ai);
    }

    [DatabaseFact]
    public async Task A_summary_is_stored_read_back_and_audited_with_the_id_only()
    {
        var (database, factory, client, ai) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            using (var missing = await client.GetAsync($"/api/gmail/messages/{FakeMessageId}/summary"))
            {
                Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
            }

            ai.Respond("The quarterly plan in three bullets.");
            using (var created = await client.PostAsync($"/api/gmail/messages/{FakeMessageId}/summary", null))
            {
                Assert.Equal(HttpStatusCode.OK, created.StatusCode);
                var body = await JsonAsync(created);
                Assert.Equal("The quarterly plan in three bullets.", body.GetProperty("summary").GetString());
                Assert.Equal("subq-savant-1.4", body.GetProperty("model").GetString());
                Assert.Equal("fake", body.GetProperty("mode").GetString());
            }

            using (var read = await client.GetAsync($"/api/gmail/messages/{FakeMessageId}/summary"))
            {
                Assert.Equal(HttpStatusCode.OK, read.StatusCode);
                Assert.Equal("The quarterly plan in three bullets.", (await JsonAsync(read)).GetProperty("summary").GetString());
            }

            await using var connection = new Npgsql.NpgsqlConnection(database.ConnectionString);
            await connection.OpenAsync();
            await using var command = new Npgsql.NpgsqlCommand(
                "SELECT action, target FROM audit_log_entries WHERE action = 'gmail.summary'", connection);
            await using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal("gmail.summary", reader.GetString(0));
            Assert.Equal(FakeMessageId, reader.GetString(1));
        }
    }

    [DatabaseFact]
    public async Task Accepting_an_action_item_creates_exactly_one_task()
    {
        var (database, factory, client, _) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            var created = await SendJsonAsync(
                client,
                HttpMethod.Post,
                "/api/gmail/action-items/accept",
                JsonSerializer.Serialize(new
                {
                    title = "Reply to Jane",
                    dueDate = "2026-12-10",
                    notes = "The quarterly plan",
                    sourceMessageId = FakeMessageId,
                }));

            Assert.Equal("Reply to Jane", created.GetProperty("title").GetString());
            Assert.Equal("2026-12-10", created.GetProperty("dueDate").GetString());

            var tasks = await SendJsonAsync(client, HttpMethod.Get, "/api/tasks");
            Assert.Equal(1, tasks.GetProperty("totalCount").GetInt32());
        }
    }

    [DatabaseFact]
    public async Task Accepting_with_several_bad_fields_reports_all_of_them()
    {
        var (database, factory, client, _) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            using var response = await client.PostAsync(
                "/api/gmail/action-items/accept",
                new StringContent(
                    """{ "title": "  ", "dueDate": "31.12.2026", "sourceMessageId": "bad id!" }""",
                    Encoding.UTF8,
                    "application/json"));

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var errors = (await JsonAsync(response)).GetProperty("errors");
            Assert.True(errors.TryGetProperty("title", out _));
            Assert.True(errors.TryGetProperty("dueDate", out _));
            Assert.True(errors.TryGetProperty("sourceMessageId", out _));

            var tasks = await SendJsonAsync(client, HttpMethod.Get, "/api/tasks");
            Assert.Equal(0, tasks.GetProperty("totalCount").GetInt32());
        }
    }

    [DatabaseFact]
    public async Task A_reply_draft_is_proposed_and_an_edit_reports_every_bad_field()
    {
        var (database, factory, client, ai) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            ai.Respond("Thanks, I will look at it.");
            using var suggested = await client.PostAsync($"/api/gmail/messages/{FakeMessageId}/reply-draft", null);
            Assert.Equal(HttpStatusCode.Created, suggested.StatusCode);

            var draft = await JsonAsync(suggested);
            var id = draft.GetProperty("id").GetGuid();
            Assert.Equal("proposed", draft.GetProperty("status").GetString(), ignoreCase: true);
            Assert.Equal("jane.roe@example.com", draft.GetProperty("to").GetString());
            Assert.Equal("Re: Quarterly plan draft", draft.GetProperty("subject").GetString());

            using var badEdit = await client.PutAsync(
                $"/api/gmail/drafts/{id}",
                new StringContent(
                    """{ "to": "not-an-address", "subject": "a\r\nBcc: attacker@example.com", "body": "" }""",
                    Encoding.UTF8,
                    "application/json"));

            Assert.Equal(HttpStatusCode.BadRequest, badEdit.StatusCode);
            var errors = (await JsonAsync(badEdit)).GetProperty("errors");
            Assert.True(errors.TryGetProperty("to", out _));
            Assert.True(errors.TryGetProperty("subject", out _));
            Assert.True(errors.TryGetProperty("body", out _));

            var edited = await SendJsonAsync(
                client,
                HttpMethod.Put,
                $"/api/gmail/drafts/{id}",
                """{ "to": "sam@example.com", "subject": "Re: other", "body": "Edited body" }""");
            Assert.Equal("sam@example.com", edited.GetProperty("to").GetString());
        }
    }

    [DatabaseFact]
    public async Task Approving_a_draft_creates_it_and_says_it_was_not_sent()
    {
        var (database, factory, client, ai) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            ai.Respond("Thanks, I will look at it.");
            var draft = await SendJsonAsync(client, HttpMethod.Post, $"/api/gmail/messages/{FakeMessageId}/reply-draft");
            var id = draft.GetProperty("id").GetGuid();

            var approved = await SendJsonAsync(client, HttpMethod.Post, $"/api/gmail/drafts/{id}/approve");

            Assert.Equal("created", approved.GetProperty("status").GetString(), ignoreCase: true);
            Assert.Equal("fake-draft-0001", approved.GetProperty("gmailDraftId").GetString());
            Assert.Equal("Draft saved in Gmail. It was not sent.", approved.GetProperty("message").GetString());

            // A second approve is a 409: the draft is claimed once.
            using var second = await client.PostAsync($"/api/gmail/drafts/{id}/approve", null);
            Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);

            // The list shows it as created.
            var list = await SendJsonAsync(client, HttpMethod.Get, "/api/gmail/drafts?status=created");
            Assert.Single(list.EnumerateArray());
        }
    }

    [DatabaseFact]
    public async Task Rejecting_then_approving_is_409_and_nothing_is_created()
    {
        var (database, factory, client, ai) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            ai.Respond("A reply.");
            var draft = await SendJsonAsync(client, HttpMethod.Post, $"/api/gmail/messages/{FakeMessageId}/reply-draft");
            var id = draft.GetProperty("id").GetGuid();

            var rejected = await SendJsonAsync(client, HttpMethod.Post, $"/api/gmail/drafts/{id}/reject");
            Assert.Equal("rejected", rejected.GetProperty("status").GetString(), ignoreCase: true);

            using var approve = await client.PostAsync($"/api/gmail/drafts/{id}/approve", null);
            Assert.Equal(HttpStatusCode.Conflict, approve.StatusCode);

            var created = await SendJsonAsync(client, HttpMethod.Get, "/api/gmail/drafts?status=created");
            Assert.Empty(created.EnumerateArray());
        }
    }

    [DatabaseFact]
    public async Task An_unknown_status_filter_is_400()
    {
        var (database, factory, client, _) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            using var response = await client.GetAsync("/api/gmail/drafts?status=nope");

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.True((await JsonAsync(response)).GetProperty("errors").TryGetProperty("status", out _));
        }
    }

    // ------------------------------------------------------------------ live mode (stub Gmail)

    private static string TokenJson =>
        "{\"access_token\":\"test-access-token\",\"expires_in\":3600,\"refresh_token\":\"test-refresh-token\"}";

    private static string MessageJson =>
        "{\"id\":\"m1\",\"threadId\":\"t1\",\"internalDate\":\"1765184400000\",\"payload\":{\"mimeType\":\"text/plain\",\"headers\":["
        + "{\"name\":\"From\",\"value\":\"Jane Roe <jane.roe@example.com>\"},"
        + "{\"name\":\"Subject\",\"value\":\"Quarterly plan\"},"
        + "{\"name\":\"Message-ID\",\"value\":\"<original@example.com>\"}],"
        + "\"body\":{\"data\":\"aGVsbG8\"}}}";

    /// <summary>Connects Google through the real API (stubbed token endpoint), then returns the client.</summary>
    private static async Task<(TestDatabase Database, ApiFactory Factory, HttpClient Client, FakeAiProvider Ai)> ConnectedAsync(
        StubHttpMessageHandler gmail,
        StubHttpMessageHandler tokens)
    {
        var database = await TestDatabase.CreateAsync();
        var ai = new FakeAiProvider();
        var factory = new ApiFactory(database.ConnectionString, migrateOnStartup: true)
        {
            GmailHandler = gmail,
            GoogleTokenHandler = tokens,
            AiProvider = ai,
        };
        // The callback answers 302 to the SPA: do not follow it into the test server.
        var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var start = await client.PostAsync("/api/google/oauth/start", null);
        start.EnsureSuccessStatusCode();
        var authorizationUrl = new Uri((await JsonAsync(start)).GetProperty("authorizationUrl").GetString()!);
        var state = System.Web.HttpUtility.ParseQueryString(authorizationUrl.Query)["state"]!;

        tokens.Enqueue(HttpStatusCode.OK, TokenJson);
        using var callback = await client.GetAsync($"/api/google/oauth/callback?code=synthetic-code&state={Uri.EscapeDataString(state)}");
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);

        return (database, factory, client, ai);
    }

    [DatabaseFact]
    public async Task A_gmail_500_on_approve_marks_the_draft_failed_and_the_answer_does_not_claim_success()
    {
        var gmail = new StubHttpMessageHandler();
        var tokens = new StubHttpMessageHandler();
        var (database, factory, client, ai) = await ConnectedAsync(gmail, tokens);
        await using (database)
        await using (factory)
        using (client)
        {
            gmail.EnqueueForPath("/messages/m1", HttpStatusCode.OK, MessageJson);
            ai.Respond("A reply.");
            var draft = await SendJsonAsync(client, HttpMethod.Post, "/api/gmail/messages/m1/reply-draft");
            var id = draft.GetProperty("id").GetGuid();

            gmail.EnqueueForPath("/drafts", HttpStatusCode.InternalServerError, """{"error":{"message":"SECRET"}}""");
            var approved = await SendJsonAsync(client, HttpMethod.Post, $"/api/gmail/drafts/{id}/approve");

            Assert.Equal("failed", approved.GetProperty("status").GetString(), ignoreCase: true);
            Assert.Equal(JsonValueKind.Null, approved.GetProperty("gmailDraftId").ValueKind);
            Assert.Equal("gmail_500", approved.GetProperty("errorCode").GetString());
            Assert.Equal("The draft was not created in Gmail.", approved.GetProperty("message").GetString());
            Assert.DoesNotContain("SECRET", approved.GetRawText(), StringComparison.Ordinal);
        }
    }

    [DatabaseFact]
    public async Task Two_parallel_approves_create_exactly_one_gmail_draft()
    {
        var gmail = new StubHttpMessageHandler();
        var tokens = new StubHttpMessageHandler();
        var (database, factory, client, ai) = await ConnectedAsync(gmail, tokens);
        await using (database)
        await using (factory)
        using (client)
        {
            gmail.EnqueueForPath("/messages/m1", HttpStatusCode.OK, MessageJson);
            ai.Respond("A reply.");
            var draft = await SendJsonAsync(client, HttpMethod.Post, "/api/gmail/messages/m1/reply-draft");
            var id = draft.GetProperty("id").GetGuid();

            gmail.EnqueueForPath("/drafts", HttpStatusCode.OK, """{"id":"gmail-1"}""");
            var first = client.PostAsync($"/api/gmail/drafts/{id}/approve", null);
            var second = client.PostAsync($"/api/gmail/drafts/{id}/approve", null);
            var responses = await Task.WhenAll(first, second);

            Assert.Equal(1, gmail.RequestCountForPath("/drafts"));
            Assert.Single(responses, response => response.IsSuccessStatusCode);
            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }
}
