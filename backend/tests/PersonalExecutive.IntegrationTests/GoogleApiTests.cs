using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using PersonalExecutive.IntegrationTests.Infrastructure;

namespace PersonalExecutive.IntegrationTests;

/// <summary>
/// End-to-end tests of the shared Google connection through the HTTP API against a throwaway
/// database: start, callback with a stubbed token endpoint, status, disconnect; and a replayed
/// callback. Nothing calls the network. They skip without <c>TEST_DATABASE_CONNECTION</c>.
/// </summary>
public sealed class GoogleApiTests
{
    private static async Task<(TestDatabase Database, ApiFactory Factory, HttpClient Client, StubHttpMessageHandler Tokens)> CreateAsync()
    {
        var database = await TestDatabase.CreateAsync();
        var tokens = new StubHttpMessageHandler();
        var factory = new ApiFactory(database.ConnectionString, migrateOnStartup: true) { GoogleTokenHandler = tokens };
        // The callback answers with a 302 to the SPA: the test client must not follow it into the
        // test server (where the SPA route does not exist and would answer 404).
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        return (database, factory, client, tokens);
    }

    private static async Task<JsonElement> StartAsync(HttpClient client)
    {
        using var response = await client.PostAsync("/api/google/oauth/start", null);
        response.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.Clone();
    }

    private static string Query(Uri uri, string name) =>
        System.Web.HttpUtility.ParseQueryString(uri.Query)[name]
        ?? throw new InvalidOperationException($"The authorization URL has no '{name}' parameter.");

    [DatabaseFact]
    public async Task Start_callback_status_disconnect_round_trip()
    {
        var (database, factory, client, tokens) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            var started = await StartAsync(client);
            var authorizationUrl = new Uri(started.GetProperty("authorizationUrl").GetString()!);
            var state = Query(authorizationUrl, "state");
            Assert.Equal("S256", Query(authorizationUrl, "code_challenge_method"));

            tokens.Enqueue(
                HttpStatusCode.OK,
                """{"access_token":"synthetic-access","expires_in":3600,"refresh_token":"synthetic-refresh","scope":"https://www.googleapis.com/auth/gmail.readonly","token_type":"Bearer"}""");

            using var callback = await client.GetAsync($"/api/google/oauth/callback?code=synthetic-code&state={Uri.EscapeDataString(state)}");
            Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
            Assert.Equal("http://localhost:5173/settings/google?result=connected", callback.Headers.Location!.ToString());
            // The code and the state never travel on to the frontend.
            Assert.DoesNotContain("synthetic-code", callback.Headers.Location.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain(state, callback.Headers.Location.ToString(), StringComparison.Ordinal);

            using var statusResponse = await client.GetAsync("/api/google/status");
            using var statusBody = JsonDocument.Parse(await statusResponse.Content.ReadAsStringAsync());
            var status = statusBody.RootElement;
            Assert.Equal("live", status.GetProperty("mode").GetString());
            Assert.True(status.GetProperty("connected").GetBoolean());
            Assert.Equal("connected", status.GetProperty("status").GetString());
            Assert.Equal("https://www.googleapis.com/auth/gmail.readonly", Assert.Single(status.GetProperty("scopes").EnumerateArray()).GetString());

            tokens.Enqueue(HttpStatusCode.OK, "");
            using var disconnect = await client.PostAsync("/api/google/disconnect", null);
            Assert.Equal(HttpStatusCode.NoContent, disconnect.StatusCode);

            using var afterwards = await client.GetAsync("/api/google/status");
            using var afterwardsBody = JsonDocument.Parse(await afterwards.Content.ReadAsStringAsync());
            Assert.False(afterwardsBody.RootElement.GetProperty("connected").GetBoolean());
            Assert.Equal("notConnected", afterwardsBody.RootElement.GetProperty("status").GetString());
        }
    }

    [DatabaseFact]
    public async Task A_replayed_callback_redirects_invalid_state_and_nothing_is_stored()
    {
        var (database, factory, client, tokens) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            var started = await StartAsync(client);
            var state = Query(new Uri(started.GetProperty("authorizationUrl").GetString()!), "state");

            tokens.Enqueue(
                HttpStatusCode.OK,
                """{"access_token":"synthetic-access","expires_in":3600,"refresh_token":"synthetic-refresh"}""");

            using var first = await client.GetAsync($"/api/google/oauth/callback?code=synthetic-code&state={Uri.EscapeDataString(state)}");
            Assert.Equal("http://localhost:5173/settings/google?result=connected", first.Headers.Location!.ToString());

            // The state is used now: the replay must not exchange the code again.
            using var replay = await client.GetAsync($"/api/google/oauth/callback?code=synthetic-code&state={Uri.EscapeDataString(state)}");
            Assert.Equal(HttpStatusCode.Redirect, replay.StatusCode);
            Assert.Equal("http://localhost:5173/settings/google?result=invalid_state", replay.Headers.Location!.ToString());
            Assert.Equal(1, tokens.CallCount);
        }
    }

    [DatabaseFact]
    public async Task An_unknown_state_redirects_invalid_state_and_stores_nothing()
    {
        var (database, factory, client, tokens) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            using var callback = await client.GetAsync("/api/google/oauth/callback?code=synthetic-code&state=never-issued");

            Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
            Assert.Equal("http://localhost:5173/settings/google?result=invalid_state", callback.Headers.Location!.ToString());
            Assert.Equal(0, tokens.CallCount);

            using var status = await client.GetAsync("/api/google/status");
            using var body = JsonDocument.Parse(await status.Content.ReadAsStringAsync());
            Assert.Equal("notConnected", body.RootElement.GetProperty("status").GetString());
        }
    }

    [DatabaseFact]
    public async Task A_denied_consent_redirects_denied()
    {
        var (database, factory, client, tokens) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            var started = await StartAsync(client);
            var state = Query(new Uri(started.GetProperty("authorizationUrl").GetString()!), "state");

            using var callback = await client.GetAsync(
                $"/api/google/oauth/callback?error=access_denied&state={Uri.EscapeDataString(state)}");

            Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
            Assert.Equal("http://localhost:5173/settings/google?result=denied", callback.Headers.Location!.ToString());
            Assert.Equal(0, tokens.CallCount);
        }
    }

    [Fact]
    public async Task Without_a_client_id_start_is_409_and_status_says_fake()
    {
        // Fake mode needs no database: only the options and the (never opened) connection string.
        // The test host loads no user-secrets, so Google:ClientId really is absent here.
        await using var factory = new ApiFactory(ApiFactory.UnreachableConnectionString);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var start = await client.PostAsync("/api/google/oauth/start", null);
        Assert.Equal(HttpStatusCode.Conflict, start.StatusCode);

        using var status = await client.GetAsync("/api/google/status");
        using var body = JsonDocument.Parse(await status.Content.ReadAsStringAsync());
        Assert.Equal("fake", body.RootElement.GetProperty("mode").GetString());
        Assert.False(body.RootElement.GetProperty("connected").GetBoolean());
    }
}
