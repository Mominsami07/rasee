using System.Net;
using System.Text.Json;
using PersonalExecutive.Application.Gmail;
using PersonalExecutive.Application.Google;
using PersonalExecutive.Infrastructure.Gmail;
using PersonalExecutive.UnitTests.TestDoubles;

namespace PersonalExecutive.UnitTests.Gmail;

/// <summary>
/// The live <see cref="GmailClient"/> against a stub handler: exact URLs and parameters, the Bearer
/// header, bounded parallel metadata fetches in list order, one retry after a 401, reconnect after
/// a second 401, 404, 429/500, and logs that never carry content or tokens.
/// </summary>
public sealed class GmailClientTests
{
    private const string BaseUrl = "https://gmail.example.test/gmail/v1/users/me";

    private static GmailClient Create(GmailStubHandler handler, ScriptedTokenService tokens, TestLogger<GmailClient>? logger = null)
    {
        var http = new HttpClient(handler) { BaseAddress = new Uri(BaseUrl.TrimEnd('/') + "/") };
        return new GmailClient(http, tokens, logger ?? new TestLogger<GmailClient>());
    }

    private static string MetadataJson(string id, string from, string subject) =>
        "{\"id\":\"" + id + "\",\"threadId\":\"thread" + id + "\",\"labelIds\":[\"INBOX\"],\"snippet\":\"snippet " + id
        + "\",\"internalDate\":\"1765184400000\",\"payload\":{\"mimeType\":\"text/plain\",\"headers\":["
        + "{\"name\":\"From\",\"value\":\"" + from + "\"},"
        + "{\"name\":\"Subject\",\"value\":\"" + subject + "\"},"
        + "{\"name\":\"Date\",\"value\":\"Mon, 8 Dec 2026 09:00:00 +0000\"}]}}";

    [Fact]
    public async Task The_list_uses_the_documented_urls_and_parameters()
    {
        var handler = new GmailStubHandler()
            .Route(
                "/messages?maxResults=25&labelIds=INBOX&q=from%3Ajane&pageToken=tok",
                HttpStatusCode.OK,
                """{"messages":[{"id":"m1","threadId":"t1"},{"id":"m2","threadId":"t2"}],"nextPageToken":"next"}""")
            .Route(GmailClient.BuildMetadataPath("m1"), HttpStatusCode.OK, MetadataJson("m1", "Jane <jane@example.com>", "One"))
            .Route(GmailClient.BuildMetadataPath("m2"), HttpStatusCode.OK, MetadataJson("m2", "Sam <sam@example.com>", "Two"));
        var tokens = new ScriptedTokenService().Always("token-1");

        var result = await Create(handler, tokens)
            .ListMessagesAsync(new GmailListQuery("from:jane", GmailLabels.Inbox, 25, "tok"), CancellationToken.None);

        Assert.Equal(2, result.Items.Count);
        Assert.Equal("next", result.NextPageToken);
        Assert.All(handler.Requests, request => Assert.Equal(HttpMethod.Get, request.Method));
        Assert.All(handler.Requests, request => Assert.Equal("Bearer token-1", request.Authorization));
    }

    [Fact]
    public async Task The_metadata_request_asks_for_from_subject_and_date_only()
    {
        var handler = new GmailStubHandler()
            .Route("/messages?maxResults=1&labelIds=INBOX", HttpStatusCode.OK, """{"messages":[{"id":"m1","threadId":"t1"}]}""")
            .Route(GmailClient.BuildMetadataPath("m1"), HttpStatusCode.OK, MetadataJson("m1", "Jane <jane@example.com>", "One"));

        await Create(handler, new ScriptedTokenService().Always("t"))
            .ListMessagesAsync(new GmailListQuery(MaxResults: 1), CancellationToken.None);

        Assert.Contains(
            handler.Requests.Select(request => request.Uri.AbsolutePath + request.Uri.Query),
            uri => uri.EndsWith("/messages/m1?format=metadata&metadataHeaders=From&metadataHeaders=Subject&metadataHeaders=Date", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Full_message_thread_and_profile_use_the_documented_urls()
    {
        var handler = new GmailStubHandler()
            .Route("/messages/m1?format=full", HttpStatusCode.OK, """{"id":"m1","threadId":"t1","payload":{"mimeType":"text/plain","body":{"data":"aGVsbG8"}}}""")
            .Route("/threads/t1?format=full", HttpStatusCode.OK, """{"id":"t1","messages":[{"id":"m1","threadId":"t1","internalDate":"1765184400000","payload":{"mimeType":"text/plain","body":{"data":"aGVsbG8"}}}]}""")
            .Route("/profile", HttpStatusCode.OK, """{"emailAddress":"demo.user@example.com"}""");
        var client = Create(handler, new ScriptedTokenService().Token("t").Token("t").Token("t"));
        var cancellationToken = CancellationToken.None;

        var message = await client.GetMessageAsync("m1", cancellationToken);
        var thread = await client.GetThreadAsync("t1", cancellationToken);
        var profile = await client.GetProfileAsync(cancellationToken);

        Assert.NotNull(message);
        Assert.Equal("hello", message.BodyText);
        Assert.NotNull(thread);
        Assert.Single(thread.Messages);
        Assert.Equal("demo.user@example.com", profile.EmailAddress);
    }

    [Fact]
    public async Task At_most_five_metadata_requests_are_in_flight_and_the_list_order_is_kept()
    {
        var ids = Enumerable.Range(1, 12).Select(index => $"m{index:D2}").ToArray();
        var handler = new GmailStubHandler { Delay = TimeSpan.FromMilliseconds(20) }
            .Route(
                "/messages?maxResults=25&labelIds=INBOX",
                HttpStatusCode.OK,
                JsonSerializer.Serialize(new { messages = ids.Select(id => new { id, threadId = "t" + id }) }));

        foreach (var (id, index) in ids.Select((id, index) => (id, index)))
        {
            // Different subjects so the order is observable in the result.
            handler.Route(GmailClient.BuildMetadataPath(id), HttpStatusCode.OK, MetadataJson(id, "X <x@example.com>", $"Subject {index}"));
        }

        var result = await Create(handler, new ScriptedTokenService().Always("t"))
            .ListMessagesAsync(new GmailListQuery(), CancellationToken.None);

        Assert.Equal(ids, result.Items.Select(item => item.Id));
        Assert.InRange(handler.MaxConcurrency, 2, GmailClient.MaxParallelMetadataRequests);
    }

    /// <summary>
    /// S3-05 live finding: the real token service uses the scoped DbContext, which allows one operation
    /// at a time. The parallel metadata fetch must never call the token service concurrently.
    /// </summary>
    [Fact]
    public async Task The_parallel_metadata_fetch_never_calls_the_token_service_concurrently()
    {
        var ids = Enumerable.Range(1, 12).Select(index => $"c{index:D2}").ToArray();
        var handler = new GmailStubHandler { Delay = TimeSpan.FromMilliseconds(20) }
            .Route(
                "/messages?maxResults=25&labelIds=INBOX",
                HttpStatusCode.OK,
                JsonSerializer.Serialize(new { messages = ids.Select(id => new { id, threadId = "t" + id }) }));
        foreach (var id in ids)
        {
            handler.Route(GmailClient.BuildMetadataPath(id), HttpStatusCode.OK, MetadataJson(id, "X <x@example.com>", "S"));
        }

        var tokens = new SingleUseContextTokenService();
        var http = new HttpClient(handler) { BaseAddress = new Uri(BaseUrl.TrimEnd('/') + "/") };
        var guarded = await new GmailClient(http, tokens, new TestLogger<GmailClient>())
            .ListMessagesAsync(new GmailListQuery(), CancellationToken.None);

        Assert.Equal(12, guarded.Items.Count);
        Assert.Equal(1, tokens.MaxConcurrentCalls);
        Assert.Equal(13, tokens.Calls);
    }

    /// <summary>Behaves like a DbContext-backed token service: throws when used by two callers at once.</summary>
    private sealed class SingleUseContextTokenService : IGoogleTokenService
    {
        private int _inFlight;

        public int MaxConcurrentCalls { get; private set; }

        public int Calls { get; private set; }

        public async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
        {
            var now = Interlocked.Increment(ref _inFlight);
            try
            {
                lock (this)
                {
                    Calls++;
                    MaxConcurrentCalls = Math.Max(MaxConcurrentCalls, now);
                }

                if (now > 1)
                {
                    throw new InvalidOperationException("A second operation was started on this context instance before a previous operation completed.");
                }

                await Task.Delay(5, cancellationToken);
                return "token";
            }
            finally
            {
                Interlocked.Decrement(ref _inFlight);
            }
        }

        public Task<string> ForceRefreshAccessTokenAsync(CancellationToken cancellationToken) => GetAccessTokenAsync(cancellationToken);
    }

    [Fact]
    public async Task A_401_refreshes_the_token_once_and_retries()
    {
        var handler = new GmailStubHandler();
        handler.Enqueue(HttpStatusCode.Unauthorized);
        handler.Enqueue(HttpStatusCode.OK, """{"emailAddress":"demo.user@example.com"}""");
        var tokens = new ScriptedTokenService().Token("stale").Token("fresh");

        var profile = await Create(handler, tokens).GetProfileAsync(CancellationToken.None);

        Assert.Equal("demo.user@example.com", profile.EmailAddress);
        Assert.Equal(1, tokens.ForcedRefreshCount);
        Assert.Equal(["get", "force"], tokens.Calls);
        Assert.Equal("Bearer stale", handler.Requests[0].Authorization);
        Assert.Equal("Bearer fresh", handler.Requests[1].Authorization);
    }

    [Fact]
    public async Task A_401_twice_is_a_reconnect_exception()
    {
        var handler = new GmailStubHandler();
        handler.Enqueue(HttpStatusCode.Unauthorized);
        handler.Enqueue(HttpStatusCode.Unauthorized);
        var tokens = new ScriptedTokenService().Token("stale").Token("fresh");

        await Assert.ThrowsAsync<GoogleReconnectRequiredException>(() =>
            Create(handler, tokens).GetProfileAsync(CancellationToken.None));

        Assert.Equal(1, tokens.ForcedRefreshCount);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task A_401_whose_refresh_needs_a_reconnect_propagates_it()
    {
        var handler = new GmailStubHandler();
        handler.Enqueue(HttpStatusCode.Unauthorized);
        var tokens = new ScriptedTokenService().Token("stale").Fail(new GoogleReconnectRequiredException("invalid_grant"));

        await Assert.ThrowsAsync<GoogleReconnectRequiredException>(() =>
            Create(handler, tokens).GetMessageAsync("m1", CancellationToken.None));
    }

    [Fact]
    public async Task A_404_is_a_typed_not_found()
    {
        var handler = new GmailStubHandler();
        handler.Enqueue(HttpStatusCode.NotFound);
        handler.Enqueue(HttpStatusCode.NotFound);
        var client = Create(handler, new ScriptedTokenService().Always("t"));

        Assert.Null(await client.GetMessageAsync("missing", CancellationToken.None));
        Assert.Null(await client.GetThreadAsync("missing", CancellationToken.None));
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task A_429_or_500_is_gmail_unavailable(HttpStatusCode status)
    {
        var handler = new GmailStubHandler();
        handler.Enqueue(status);

        await Assert.ThrowsAsync<GmailUnavailableException>(() =>
            Create(handler, new ScriptedTokenService().Token("t")).GetMessageAsync("m1", CancellationToken.None));

        // No retry loop: exactly one request.
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task The_logs_never_contain_a_subject_snippet_address_query_or_token()
    {
        var logger = new TestLogger<GmailClient>();
        var handler = new GmailStubHandler()
            .Route(
                "/messages?maxResults=25&labelIds=INBOX&q=secret-query",
                HttpStatusCode.OK,
                """{"messages":[{"id":"m1","threadId":"t1"}]}""")
            .Route(
                GmailClient.BuildMetadataPath("m1"),
                HttpStatusCode.OK,
                MetadataJson("m1", "Secret Person <secret.person@example.com>", "Secret subject"));
        var tokens = new ScriptedTokenService().Always("secret-token-value");

        await Create(handler, tokens, logger)
            .ListMessagesAsync(new GmailListQuery("secret-query"), CancellationToken.None);

        Assert.NotEmpty(logger.Messages);
        foreach (var message in logger.Messages)
        {
            Assert.DoesNotContain("Secret subject", message, StringComparison.Ordinal);
            Assert.DoesNotContain("secret.person@example.com", message, StringComparison.Ordinal);
            Assert.DoesNotContain("snippet", message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("secret-query", message, StringComparison.Ordinal);
            Assert.DoesNotContain("secret-token-value", message, StringComparison.Ordinal);
        }
    }
}
