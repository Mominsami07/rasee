using System.Net;
using System.Text.Json;
using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Infrastructure.Calendar;
using PersonalExecutive.UnitTests.TestDoubles;

namespace PersonalExecutive.UnitTests.Calendar;

/// <summary>
/// The live <see cref="CalendarClient"/> against a stub handler: the exact list URL and query
/// (encoded times), pagination over two pages, one retry after a 401, 429/500 as unavailable, the
/// insert URL and its strictly limited body, the 409 already-exists exception, the 403 reason code,
/// the page limit, and logs that never carry event text.
/// </summary>
public sealed class CalendarClientTests
{
    private const string BaseUrl = "https://calendar.example.test/calendar/v3";

    private static readonly DateTimeOffset From = new(2026, 3, 29, 0, 0, 0, TimeSpan.FromHours(1));
    private static readonly DateTimeOffset To = new(2026, 3, 30, 0, 0, 0, TimeSpan.FromHours(2));

    private static CalendarClient Create(
        CalendarStubHandler handler,
        CalendarScriptedTokenService? tokens = null,
        TestLogger<CalendarClient>? logger = null) =>
        new(
            new HttpClient(handler) { BaseAddress = new Uri(BaseUrl.TrimEnd('/') + "/") },
            tokens ?? new CalendarScriptedTokenService().Always("token-1"),
            logger ?? new TestLogger<CalendarClient>());

    private static string EventJson(string id, string start = "2026-03-29T10:00:00+02:00", string end = "2026-03-29T11:00:00+02:00") =>
        "{\"id\":\"" + id + "\",\"summary\":\"Secret meeting\",\"description\":\"<b>secret</b>\",\"location\":\"Secret room\","
        + "\"start\":{\"dateTime\":\"" + start + "\"},\"end\":{\"dateTime\":\"" + end + "\"}}";

    [Fact]
    public async Task The_list_uses_the_documented_url_and_encoded_times()
    {
        var expectedPath = CalendarClient.BuildListPath(From, To, null);
        var handler = new CalendarStubHandler()
            .Route(expectedPath, HttpStatusCode.OK, $$"""{"items":[{{EventJson("e1")}}]}""");

        var events = await Create(handler).ListEventsAsync(From, To, CancellationToken.None);

        Assert.Equal("e1", Assert.Single(events).Id);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("Bearer token-1", request.Authorization);

        var query = System.Web.HttpUtility.ParseQueryString(request.Uri.Query);
        Assert.Equal("true", query["singleEvents"]);
        Assert.Equal("startTime", query["orderBy"]);
        Assert.Equal("250", query["maxResults"]);
        Assert.Equal("2026-03-29T00:00:00.0000000+01:00", query["timeMin"]);
        Assert.Equal("2026-03-30T00:00:00.0000000+02:00", query["timeMax"]);
        Assert.Null(query["pageToken"]);
        Assert.Equal("/calendar/v3/calendars/primary/events", request.Uri.AbsolutePath);
    }

    [Fact]
    public async Task The_list_follows_next_page_token_over_two_pages()
    {
        var handler = new CalendarStubHandler()
            .Route(CalendarClient.BuildListPath(From, To, null), HttpStatusCode.OK, $$"""{"items":[{{EventJson("e1")}}],"nextPageToken":"page 2/+"}""")
            .Route(CalendarClient.BuildListPath(From, To, "page 2/+"), HttpStatusCode.OK, $$"""{"items":[{{EventJson("e2")}}]}""");

        var events = await Create(handler).ListEventsAsync(From, To, CancellationToken.None);

        Assert.Equal(["e1", "e2"], events.Select(entry => entry.Id));
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal("page 2/+", System.Web.HttpUtility.ParseQueryString(handler.Requests[1].Uri.Query)["pageToken"]);
    }

    [Fact]
    public async Task A_401_refreshes_the_token_once_and_retries()
    {
        var handler = new CalendarStubHandler();
        handler.Enqueue(HttpStatusCode.Unauthorized);
        handler.Enqueue(HttpStatusCode.OK, $$"""{"items":[{{EventJson("e1")}}]}""");
        var tokens = new CalendarScriptedTokenService().Token("stale").Token("fresh");

        var events = await Create(handler, tokens).ListEventsAsync(From, To, CancellationToken.None);

        Assert.Single(events);
        Assert.Equal(1, tokens.ForcedRefreshCount);
        Assert.Equal(["get", "force"], tokens.Calls);
        Assert.Equal("Bearer stale", handler.Requests[0].Authorization);
        Assert.Equal("Bearer fresh", handler.Requests[1].Authorization);
    }

    [Fact]
    public async Task A_401_twice_is_a_reconnect_exception()
    {
        var handler = new CalendarStubHandler();
        handler.Enqueue(HttpStatusCode.Unauthorized);
        handler.Enqueue(HttpStatusCode.Unauthorized);
        var tokens = new CalendarScriptedTokenService().Token("stale").Token("fresh");

        await Assert.ThrowsAsync<PersonalExecutive.Application.Google.GoogleReconnectRequiredException>(() =>
            Create(handler, tokens).ListEventsAsync(From, To, CancellationToken.None));

        Assert.Equal(1, tokens.ForcedRefreshCount);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task A_429_or_500_is_calendar_unavailable(HttpStatusCode status)
    {
        var handler = new CalendarStubHandler();
        handler.Enqueue(status);

        await Assert.ThrowsAsync<CalendarUnavailableException>(() =>
            Create(handler).ListEventsAsync(From, To, CancellationToken.None));

        // No retry loop: exactly one request.
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task A_timeout_is_calendar_unavailable()
    {
        var handler = new CalendarStubHandler { TransportFailure = new TaskCanceledException("timeout") };

        await Assert.ThrowsAsync<CalendarUnavailableException>(() =>
            Create(handler).ListEventsAsync(From, To, CancellationToken.None));
    }

    [Fact]
    public async Task A_403_keeps_only_the_google_reason_code()
    {
        var handler = new CalendarStubHandler();
        handler.Enqueue(
            HttpStatusCode.Forbidden,
            """{"error":{"code":403,"message":"Calendar API has not been used","errors":[{"reason":"accessNotConfigured","message":"SECRET"}]}}""");

        var exception = await Assert.ThrowsAsync<CalendarRequestException>(() =>
            Create(handler).ListEventsAsync(From, To, CancellationToken.None));

        Assert.Equal("accessNotConfigured", exception.ErrorCode);
        Assert.Equal(403, exception.StatusCode);
        Assert.DoesNotContain("SECRET", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task More_than_twenty_pages_is_a_typed_error()
    {
        var handler = new CalendarStubHandler();
        for (var page = 0; page < CalendarClient.MaxPages; page++)
        {
            handler.Enqueue(HttpStatusCode.OK, $$"""{"items":[{{EventJson("e" + page)}}],"nextPageToken":"p{{page + 1}}"}""");
        }

        await Assert.ThrowsAsync<CalendarTooManyPagesException>(() =>
            Create(handler).ListEventsAsync(From, To, CancellationToken.None));

        Assert.Equal(CalendarClient.MaxPages, handler.Requests.Count);
    }

    [Fact]
    public async Task The_insert_url_has_no_invitations_and_no_conference_and_the_body_only_the_allowed_properties()
    {
        var handler = new CalendarStubHandler();
        handler.Enqueue(HttpStatusCode.OK, """{"id":"0123456789abcdef0123456789abcdef","summary":"Plan","htmlLink":"https://calendar.example.test/e"}""");
        var insert = new CalendarEventInsert(
            Id: "0123456789abcdef0123456789abcdef",
            Summary: "Plan",
            Description: "Description",
            Location: "Room",
            Start: From,
            End: To,
            TimeZone: "Europe/Berlin");

        var created = await Create(handler).InsertEventAsync(insert, CancellationToken.None);

        Assert.Equal("0123456789abcdef0123456789abcdef", created.Id);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("/calendar/v3/calendars/primary/events", request.Uri.AbsolutePath);
        Assert.Equal("?sendUpdates=none&conferenceDataVersion=0", request.Uri.Query);

        using var body = JsonDocument.Parse(request.Body!);
        var properties = body.RootElement.EnumerateObject().Select(property => property.Name).OrderBy(name => name, StringComparer.Ordinal);
        Assert.Equal(["description", "end", "id", "location", "start", "summary"], properties);
        Assert.Equal(insert.Id, body.RootElement.GetProperty("id").GetString());
        Assert.Equal("Europe/Berlin", body.RootElement.GetProperty("start").GetProperty("timeZone").GetString());
        Assert.Equal("Europe/Berlin", body.RootElement.GetProperty("end").GetProperty("timeZone").GetString());
        Assert.DoesNotContain("attendees", request.Body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("recurrence", request.Body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("conferenceData\"", request.Body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("reminders", request.Body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task An_insert_without_description_or_location_writes_only_the_given_fields()
    {
        var handler = new CalendarStubHandler();
        handler.Enqueue(HttpStatusCode.OK, """{"id":"abc","start":{"dateTime":"2026-03-29T10:00:00Z"},"end":{"dateTime":"2026-03-29T11:00:00Z"}}""");

        await Create(handler).InsertEventAsync(
            new CalendarEventInsert("abc", "Plan", null, null, From, To, "UTC"),
            CancellationToken.None);

        using var body = JsonDocument.Parse(Assert.Single(handler.Requests).Body!);
        Assert.False(body.RootElement.TryGetProperty("description", out _));
        Assert.False(body.RootElement.TryGetProperty("location", out _));
    }

    [Fact]
    public async Task An_insert_409_is_the_already_exists_exception()
    {
        var handler = new CalendarStubHandler();
        handler.Enqueue(HttpStatusCode.Conflict, """{"error":{"code":409}}""");

        var exception = await Assert.ThrowsAsync<CalendarEventAlreadyExistsException>(() =>
            Create(handler).InsertEventAsync(new CalendarEventInsert("abc", "Plan", null, null, From, To, "UTC"), CancellationToken.None));

        Assert.Equal("abc", exception.EventId);
    }

    [Fact]
    public async Task A_get_404_is_null_and_a_found_event_is_returned()
    {
        var handler = new CalendarStubHandler();
        handler.Enqueue(HttpStatusCode.NotFound);
        handler.Enqueue(HttpStatusCode.OK, EventJson("evt/with space"));

        var client = Create(handler);
        Assert.Null(await client.GetEventAsync("missing", CancellationToken.None));
        Assert.Equal("evt/with space", (await client.GetEventAsync("evt/with space", CancellationToken.None))!.Id);

        Assert.Equal("calendars/primary/events/evt%2Fwith%20space", handler.Requests[1].Uri.AbsolutePath.TrimStart('/').Replace("calendar/v3/", string.Empty, StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_logs_never_contain_the_summary_description_location_or_attendee_address()
    {
        var logger = new TestLogger<CalendarClient>();
        var handler = new CalendarStubHandler()
            .Route(
                CalendarClient.BuildListPath(From, To, null),
                HttpStatusCode.OK,
                """{"items":[{"id":"e1","summary":"Secret summit","description":"Secret plan","location":"Secret vault","attendees":[{"email":"secret.person@example.com"}],"start":{"dateTime":"2026-03-29T10:00:00Z"},"end":{"dateTime":"2026-03-29T11:00:00Z"}}]}""");

        await Create(handler, logger: logger).ListEventsAsync(From, To, CancellationToken.None);

        Assert.NotEmpty(logger.Messages);
        foreach (var message in logger.Messages)
        {
            Assert.DoesNotContain("Secret summit", message, StringComparison.Ordinal);
            Assert.DoesNotContain("Secret plan", message, StringComparison.Ordinal);
            Assert.DoesNotContain("Secret vault", message, StringComparison.Ordinal);
            Assert.DoesNotContain("secret.person@example.com", message, StringComparison.Ordinal);
            Assert.DoesNotContain("token-1", message, StringComparison.Ordinal);
        }
    }
}
