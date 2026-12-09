using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Google;

namespace PersonalExecutive.Infrastructure.Calendar;

/// <summary>
/// The live Calendar calls over a named <see cref="HttpClient"/> (base <c>Google:CalendarBaseUrl</c>,
/// <c>docs/GOOGLE_API.md</c>): GET only, plus the one POST that creates an event.
/// <list type="bullet">
/// <item><c>GET calendars/primary/events?singleEvents=true&amp;orderBy=startTime&amp;timeMin=..&amp;timeMax=..&amp;maxResults=250[&amp;pageToken=..]</c>,
/// every page, at most 20.</item>
/// <item><c>GET calendars/primary/events/{id}</c> (404 = null).</item>
/// <item><c>POST calendars/primary/events?sendUpdates=none&amp;conferenceDataVersion=0</c> with the
/// proposal's id, summary, description, location, start and end (nothing else).</item>
/// </list>
/// 401: one forced token refresh and one retry, a second 401 is
/// <see cref="GoogleReconnectRequiredException"/> (409). 429, 5xx and an unreachable host:
/// <see cref="CalendarUnavailableException"/> (503). 403 and other refusals:
/// <see cref="CalendarRequestException"/> with Google's reason code only. A 409 on insert is
/// <see cref="CalendarEventAlreadyExistsException"/>. Logging: one line per call with the
/// operation, the status and the duration; bodies, summaries, descriptions, locations, addresses
/// and tokens are never logged.
/// </summary>
public sealed class CalendarClient : ICalendarClient
{
    public const string HttpClientName = "Calendar";

    /// <summary>The page size of the list (Google's default and our fixed value).</summary>
    public const int PageSize = 250;

    /// <summary>The list stops after this many pages with a typed error.</summary>
    public const int MaxPages = 20;

    /// <summary>The primary calendar: the only calendar this app reads or writes.</summary>
    public const string PrimaryEventsPath = "calendars/primary/events";

    private readonly HttpClient _httpClient;
    private readonly IGoogleTokenService _tokenService;
    private readonly ILogger<CalendarClient> _logger;

    public CalendarClient(HttpClient httpClient, IGoogleTokenService tokenService, ILogger<CalendarClient> logger)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _tokenService = tokenService ?? throw new ArgumentNullException(nameof(tokenService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public string Mode => CalendarModes.Live;

    public async Task<IReadOnlyList<CalendarEvent>> ListEventsAsync(
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken)
    {
        var events = new List<CalendarEvent>();
        string? pageToken = null;

        for (var page = 0; page < MaxPages; page++)
        {
            var (status, json) = await GetAsync(BuildListPath(from, to, pageToken), "list events", cancellationToken)
                .ConfigureAwait(false);

            if (status == HttpStatusCode.NotFound)
            {
                return events;
            }

            var (pageEvents, nextPageToken) = CalendarEventMapper.ParseEventList(json);
            events.AddRange(pageEvents);

            if (string.IsNullOrEmpty(nextPageToken))
            {
                return events;
            }

            pageToken = nextPageToken;
        }

        throw new CalendarTooManyPagesException();
    }

    public async Task<CalendarEvent?> GetEventAsync(string id, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        var (status, json) = await GetAsync($"{PrimaryEventsPath}/{Uri.EscapeDataString(id)}", "get event", cancellationToken)
            .ConfigureAwait(false);

        return status == HttpStatusCode.NotFound ? null : CalendarEventMapper.ParseEvent(json);
    }

    public async Task<CalendarEvent> InsertEventAsync(CalendarEventInsert insert, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(insert);

        var body = BuildInsertBody(insert);
        var token = await _tokenService.GetAccessTokenAsync(cancellationToken).ConfigureAwait(false);
        var (status, json) = await SendAsync(HttpMethod.Post, InsertPath(), body, token, "insert event", cancellationToken)
            .ConfigureAwait(false);

        if (status == HttpStatusCode.Unauthorized)
        {
            _logger.LogInformation("Calendar {Operation}: status 401, refreshing the token once.", "insert event");
            var refreshed = await _tokenService.ForceRefreshAccessTokenAsync(cancellationToken).ConfigureAwait(false);
            (status, json) = await SendAsync(HttpMethod.Post, InsertPath(), body, refreshed, "insert event", cancellationToken)
                .ConfigureAwait(false);

            if (status == HttpStatusCode.Unauthorized)
            {
                throw new GoogleReconnectRequiredException("invalid_token");
            }
        }

        if (status == HttpStatusCode.Conflict)
        {
            throw new CalendarEventAlreadyExistsException(insert.Id);
        }

        ThrowIfFailure(status, json);

        // A 2xx means Google created the event. If its answer cannot be read back completely, the
        // event we asked for is what exists (never a failure: it WAS created).
        return CalendarEventMapper.ParseEvent(json)
            ?? new CalendarEvent(
                insert.Id,
                CalendarEvent.StatusConfirmed,
                insert.Summary,
                insert.Description,
                insert.Location,
                insert.Start,
                insert.End,
                AllDay: false,
                CalendarEvent.TransparencyOpaque,
                MyResponseStatus: null,
                OrganizerSelf: true,
                HtmlLink: null);
    }

    /// <summary>The exact list path of one page: only the documented parameters.</summary>
    public static string BuildListPath(DateTimeOffset from, DateTimeOffset to, string? pageToken)
    {
        var parameters = new List<string>
        {
            "singleEvents=true",
            "orderBy=startTime",
            $"timeMin={Uri.EscapeDataString(CalendarEventMapper.FormatDateTime(from))}",
            $"timeMax={Uri.EscapeDataString(CalendarEventMapper.FormatDateTime(to))}",
            $"maxResults={PageSize.ToString(CultureInfo.InvariantCulture)}",
        };

        if (!string.IsNullOrEmpty(pageToken))
        {
            parameters.Add($"pageToken={Uri.EscapeDataString(pageToken)}");
        }

        return $"{PrimaryEventsPath}?{string.Join('&', parameters)}";
    }

    /// <summary>The insert path: no invitations (<c>sendUpdates=none</c>), no conference data.</summary>
    public static string InsertPath() => $"{PrimaryEventsPath}?sendUpdates=none&conferenceDataVersion=0";

    /// <summary>
    /// The insert body: exactly <c>id</c>, <c>summary</c>, the optional <c>description</c> and
    /// <c>location</c>, and <c>start</c>/<c>end</c> as <c>{ dateTime, timeZone }</c>. No attendees,
    /// recurrence, conferenceData or reminders.
    /// </summary>
    public static string BuildInsertBody(CalendarEventInsert insert)
    {
        ArgumentNullException.ThrowIfNull(insert);

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("id", insert.Id);
            writer.WriteString("summary", insert.Summary);
            if (!string.IsNullOrEmpty(insert.Description))
            {
                writer.WriteString("description", insert.Description);
            }

            if (!string.IsNullOrEmpty(insert.Location))
            {
                writer.WriteString("location", insert.Location);
            }

            WriteBoundary(writer, "start", insert.Start, insert.TimeZone);
            WriteBoundary(writer, "end", insert.End, insert.TimeZone);
            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static void WriteBoundary(Utf8JsonWriter writer, string property, DateTimeOffset value, string timeZone)
    {
        writer.WriteStartObject(property);
        writer.WriteString("dateTime", CalendarEventMapper.FormatDateTime(value));
        writer.WriteString("timeZone", timeZone);
        writer.WriteEndObject();
    }

    /// <summary>
    /// One GET with the bearer token. A 401 forces one refresh and one retry (a second 401 is a
    /// reconnect); 429 and 5xx are unavailable; 403 and other refusals carry Google's reason code.
    /// </summary>
    private async Task<(HttpStatusCode Status, string Body)> GetAsync(string path, string operation, CancellationToken cancellationToken)
    {
        var token = await _tokenService.GetAccessTokenAsync(cancellationToken).ConfigureAwait(false);
        var (status, json) = await SendAsync(HttpMethod.Get, path, content: null, token, operation, cancellationToken)
            .ConfigureAwait(false);

        if (status == HttpStatusCode.Unauthorized)
        {
            _logger.LogInformation("Calendar {Operation}: status 401, refreshing the token once.", operation);

            // A rejected refresh token is a reconnect (409), thrown by the token service itself.
            var refreshed = await _tokenService.ForceRefreshAccessTokenAsync(cancellationToken).ConfigureAwait(false);
            (status, json) = await SendAsync(HttpMethod.Get, path, content: null, refreshed, operation, cancellationToken)
                .ConfigureAwait(false);

            if (status == HttpStatusCode.Unauthorized)
            {
                throw new GoogleReconnectRequiredException("invalid_token");
            }
        }

        ThrowIfFailure(status, json);
        return (status, json);
    }

    /// <summary>Maps a non-success status (a 404 is for the caller).</summary>
    private static void ThrowIfFailure(HttpStatusCode status, string body)
    {
        if ((int)status is >= 200 and < 300 || status == HttpStatusCode.NotFound)
        {
            return;
        }

        if (status == HttpStatusCode.TooManyRequests || (int)status >= 500)
        {
            throw new CalendarUnavailableException();
        }

        throw new CalendarRequestException(
            CalendarEventMapper.ParseErrorReason(body) ?? $"http_{(int)status}",
            (int)status);
    }

    /// <summary>One HTTP call; returns the status and the body (read, never logged).</summary>
    private async Task<(HttpStatusCode Status, string Body)> SendAsync(
        HttpMethod method,
        string path,
        string? content,
        string token,
        string operation,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            using var request = new HttpRequestMessage(method, path.TrimStart('/'));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (content is not null)
            {
                request.Content = new StringContent(content, System.Text.Encoding.UTF8, "application/json");
            }

            using var response = await _httpClient
                .SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken)
                .ConfigureAwait(false);

            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            stopwatch.Stop();

            _logger.LogInformation(
                "Calendar {Operation}: status {Status} in {DurationMs} ms.",
                operation,
                ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture),
                (long)stopwatch.Elapsed.TotalMilliseconds);

            return (response.StatusCode, body);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            // A timeout (not a cancellation by the caller) is the same as an unreachable Google.
            stopwatch.Stop();
            _logger.LogWarning(
                "Calendar {Operation}: the endpoint did not answer after {DurationMs} ms.",
                operation,
                (long)stopwatch.Elapsed.TotalMilliseconds);
            throw new CalendarUnavailableException(CalendarUnavailableException.DefaultMessage, exception);
        }
    }
}
