using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using PersonalExecutive.IntegrationTests.Infrastructure;

namespace PersonalExecutive.IntegrationTests;

public sealed class ApiSmokeTests
{
    [Fact]
    public async Task Health_live_returns_200_json_healthy_without_a_database()
    {
        await using var factory = new ApiFactory(ApiFactory.UnreachableConnectionString);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/live");
        var content = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        using var body = ApiFactory.ParseJson(content);
        var root = body.RootElement;
        Assert.Equal("Healthy", root.GetProperty("status").GetString());
        Assert.Equal("PersonalExecutive.Api", root.GetProperty("service").GetString());
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("timestampUtc").GetString()));
        Assert.Empty(root.GetProperty("checks").EnumerateArray());
    }

    [Fact]
    public async Task Swagger_document_is_served_in_development()
    {
        await using var factory = new ApiFactory(ApiFactory.UnreachableConnectionString);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/swagger/v1/swagger.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = ApiFactory.ParseJson(await response.Content.ReadAsStringAsync());
        Assert.Equal("Personal Executive Agent API", body.RootElement.GetProperty("info").GetProperty("title").GetString());
    }

    [Fact]
    public async Task Unknown_route_returns_404_problem_details()
    {
        await using var factory = new ApiFactory(ApiFactory.UnreachableConnectionString);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var body = ApiFactory.ParseJson(await response.Content.ReadAsStringAsync());
        Assert.Equal(404, body.RootElement.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(body.RootElement.GetProperty("title").GetString()));
    }

    [Fact]
    public async Task Health_endpoints_reject_other_methods_with_405_problem_details()
    {
        await using var factory = new ApiFactory(ApiFactory.UnreachableConnectionString);
        using var client = factory.CreateClient();

        foreach (var path in new[] { "/health/live", "/health/ready" })
        {
            using var response = await client.PostAsync(path, content: null);

            Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

            using var body = ApiFactory.ParseJson(await response.Content.ReadAsStringAsync());
            Assert.Equal(405, body.RootElement.GetProperty("status").GetInt32());
        }
    }

    [Fact]
    public async Task Health_endpoints_accept_head()
    {
        await using var factory = new ApiFactory(ApiFactory.UnreachableConnectionString);
        using var client = factory.CreateClient();

        using var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/health/live"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Health_ready_returns_503_when_the_database_is_unreachable()
    {
        // Always runs: an unreachable loopback port plus the health check's short timeout.
        await using var factory = new ApiFactory(ApiFactory.UnreachableConnectionString);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        using var body = ApiFactory.ParseJson(await response.Content.ReadAsStringAsync());
        var root = body.RootElement;
        Assert.Equal("Unhealthy", root.GetProperty("status").GetString());
        var check = Assert.Single(root.GetProperty("checks").EnumerateArray());
        Assert.Equal("postgres", check.GetProperty("name").GetString());
        Assert.Equal("Unhealthy", check.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.String, check.GetProperty("description").ValueKind);
    }

    [Fact]
    public async Task Health_ready_answers_within_the_timeout_when_the_database_accepts_but_never_responds()
    {
        // A TCP listener that accepts connections and never sends anything: the driver's connect
        // can hang here indefinitely, so the health check's own timeout must end the request.
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var stopAccepting = new CancellationTokenSource();
        var accepted = new List<TcpClient>();
        var acceptLoop = Task.Run(async () =>
        {
            try
            {
                while (!stopAccepting.IsCancellationRequested)
                {
                    var client = await listener.AcceptTcpClientAsync(stopAccepting.Token);
                    lock (accepted)
                    {
                        accepted.Add(client);
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
        });

        try
        {
            var connectionString = $"Host=127.0.0.1;Port={port};Database=personal_executive_test;Username=test;Pooling=false";
            await using var factory = new ApiFactory(connectionString);
            using var client = factory.CreateClient();

            var stopwatch = Stopwatch.StartNew();
            using var response = await client.GetAsync("/health/ready");
            stopwatch.Stop();

            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(8), $"Readiness answered after {stopwatch.Elapsed.TotalSeconds:0.0} s; the 5 s timeout is not enforced.");

            using var body = ApiFactory.ParseJson(await response.Content.ReadAsStringAsync());
            var root = body.RootElement;
            Assert.Equal("Unhealthy", root.GetProperty("status").GetString());
            var check = Assert.Single(root.GetProperty("checks").EnumerateArray());
            Assert.Equal("postgres", check.GetProperty("name").GetString());
            Assert.Equal("Unhealthy", check.GetProperty("status").GetString());
            Assert.Contains("did not respond within 5 s", check.GetProperty("description").GetString(), StringComparison.Ordinal);
        }
        finally
        {
            stopAccepting.Cancel();
            listener.Stop();
            lock (accepted)
            {
                foreach (var client in accepted)
                {
                    client.Dispose();
                }
            }

            await acceptLoop;
        }
    }

    [DatabaseFact]
    public async Task Health_ready_returns_200_with_a_real_database()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var factory = new ApiFactory(database.ConnectionString);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = ApiFactory.ParseJson(await response.Content.ReadAsStringAsync());
        var root = body.RootElement;
        Assert.Equal("Healthy", root.GetProperty("status").GetString());
        var check = Assert.Single(root.GetProperty("checks").EnumerateArray());
        Assert.Equal("postgres", check.GetProperty("name").GetString());
        Assert.Equal("Healthy", check.GetProperty("status").GetString());
    }
}
