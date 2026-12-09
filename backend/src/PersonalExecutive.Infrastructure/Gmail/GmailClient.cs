using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Logging;
using PersonalExecutive.Application.Gmail;
using PersonalExecutive.Application.Google;

namespace PersonalExecutive.Infrastructure.Gmail;

/// <summary>
/// The live Gmail reads over a typed <see cref="HttpClient"/> (base <c>Google:GmailBaseUrl</c>,
/// <c>docs/GOOGLE_API.md</c>): GET only.
/// <list type="bullet">
/// <item><c>GET /messages?maxResults=&amp;labelIds=&amp;q=&amp;pageToken=</c> (the response has only
/// id and threadId), then one metadata request per id (<c>format=metadata</c> with From, Subject,
/// Date), at most 5 in flight, results in the list order.</item>
/// <item><c>GET /messages/{id}?format=full</c>, <c>GET /threads/{id}?format=full</c> and
/// <c>GET /profile</c>.</item>
/// <item>401: one forced token refresh and one retry; a second 401 is
/// <see cref="GoogleReconnectRequiredException"/> (409). 404: null (a typed not-found). 429 and 5xx:
/// <see cref="GmailUnavailableException"/> (503), no retry loop.</item>
/// </list>
/// Logging: one line per call with the operation, the status and the duration, or a failure with
/// the operation and the outcome. Bodies, subjects, addresses, snippets, queries and tokens are
/// never logged.
/// </summary>
public sealed class GmailClient : IGmailClient
{
    public const string HttpClientName = "Gmail";

    /// <summary>Metadata requests in flight at once (the list makes one per message).</summary>
    public const int MaxParallelMetadataRequests = 5;

    private readonly HttpClient _httpClient;
    private readonly IGoogleTokenService _tokenService;
    private readonly ILogger<GmailClient> _logger;

    /// <summary>
    /// The token service reads and writes the scoped DbContext, which allows one operation at a time.
    /// The metadata requests run in parallel, so every token call goes through this gate (S3-05 live
    /// finding: parallel GetAccessTokenAsync calls threw "A second operation was started on this context").
    /// </summary>
    private readonly SemaphoreSlim _tokenGate = new(1, 1);

    public GmailClient(HttpClient httpClient, IGoogleTokenService tokenService, ILogger<GmailClient> logger)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _tokenService = tokenService ?? throw new ArgumentNullException(nameof(tokenService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public string Mode => GmailModes.Live;

    public async Task<GmailListResult> ListMessagesAsync(GmailListQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var listJson = await GetAsync(BuildListPath(query), "list messages", cancellationToken).ConfigureAwait(false)
            ?? throw new GmailUnavailableException();

        var ids = GmailPayloadMapper.ParseMessageIds(listJson);
        var nextPageToken = GmailPayloadMapper.ParseNextPageToken(listJson);

        var items = await FetchMetadataAsync(ids, cancellationToken).ConfigureAwait(false);
        return new GmailListResult(items, nextPageToken);
    }

    public async Task<GmailMessageDetail?> GetMessageAsync(string id, CancellationToken cancellationToken)
    {
        var json = await GetAsync($"/messages/{id}?format=full", "get message", cancellationToken).ConfigureAwait(false);
        return json is null ? null : GmailPayloadMapper.ParseMessage(json);
    }

    public async Task<GmailThread?> GetThreadAsync(string id, CancellationToken cancellationToken)
    {
        var json = await GetAsync($"/threads/{id}?format=full", "get thread", cancellationToken).ConfigureAwait(false);
        return json is null ? null : GmailPayloadMapper.ParseThread(json);
    }

    public async Task<GmailProfile> GetProfileAsync(CancellationToken cancellationToken)
    {
        var json = await GetAsync("/profile", "get profile", cancellationToken).ConfigureAwait(false)
            ?? throw new GmailUnavailableException();
        return GmailPayloadMapper.ParseProfile(json);
    }

    /// <summary>
    /// <c>POST drafts</c> (the only non-GET request of this client) with
    /// <c>{"message":{"raw":&lt;base64url RFC 2822&gt;,"threadId":...}}</c>. The raw message is built by
    /// <see cref="Rfc2822MessageBuilder"/>, which cannot produce an injected header. A non-2xx answer
    /// is a <see cref="GmailDraftException"/> carrying a short code (the HTTP status), never the body:
    /// the caller must not report a draft that Gmail did not confirm.
    /// </summary>
    public async Task<string> CreateDraftAsync(
        string to,
        string subject,
        string body,
        string? threadId,
        string? inReplyToMessageIdHeader,
        CancellationToken cancellationToken)
    {
        var raw = Rfc2822MessageBuilder.BuildRaw(to, subject, body, inReplyToMessageIdHeader);

        var token = await GetTokenAsync(cancellationToken).ConfigureAwait(false);
        var (status, json) = await SendDraftAsync(raw, threadId, token, cancellationToken).ConfigureAwait(false);

        if (status == HttpStatusCode.Unauthorized)
        {
            _logger.LogInformation("Gmail {Operation}: status 401, refreshing the token once.", "create draft");

            // A rejected refresh token is a reconnect (409), thrown by the token service itself.
            var refreshed = await ForceRefreshTokenAsync(cancellationToken).ConfigureAwait(false);
            (status, json) = await SendDraftAsync(raw, threadId, refreshed, cancellationToken).ConfigureAwait(false);

            if (status == HttpStatusCode.Unauthorized)
            {
                throw new GoogleReconnectRequiredException("invalid_token");
            }
        }

        if (status is not (HttpStatusCode.OK or HttpStatusCode.Created))
        {
            throw new GmailDraftException($"gmail_{(int)status}");
        }

        return GmailPayloadMapper.ParseDraftId(json)
            ?? throw new GmailDraftException("gmail_unreadable_answer");
    }

    /// <summary>
    /// One POST of the draft. Returns the status and body; the body is read (for the draft id) but
    /// never logged.
    /// </summary>
    private async Task<(HttpStatusCode Status, string Body)> SendDraftAsync(
        string raw,
        string? threadId,
        string token,
        CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        using (var writer = new System.Text.Json.Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteStartObject("message");
            writer.WriteString("raw", raw);
            if (!string.IsNullOrEmpty(threadId))
            {
                writer.WriteString("threadId", threadId);
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        var stopwatch = Stopwatch.StartNew();
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "drafts")
            {
                Content = new StringContent(
                    System.Text.Encoding.UTF8.GetString(buffer.ToArray()),
                    System.Text.Encoding.UTF8,
                    "application/json"),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            using var response = await _httpClient
                .SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken)
                .ConfigureAwait(false);

            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            stopwatch.Stop();

            _logger.LogInformation(
                "Gmail {Operation}: status {Status} in {DurationMs} ms.",
                "create draft",
                ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture),
                (long)stopwatch.Elapsed.TotalMilliseconds);

            return (response.StatusCode, responseBody);
        }
        catch (HttpRequestException exception)
        {
            stopwatch.Stop();
            _logger.LogWarning("Gmail {Operation}: the endpoint is unreachable after {DurationMs} ms.", "create draft", (long)stopwatch.Elapsed.TotalMilliseconds);
            throw new GmailUnavailableException(GmailUnavailableException.DefaultMessage, exception);
        }
    }

    /// <summary>The documented list parameters, only the ones that differ from Gmail's defaults.</summary>
    public static string BuildListPath(GmailListQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        var parameters = new List<string>
        {
            $"maxResults={query.MaxResults.ToString(CultureInfo.InvariantCulture)}",
            $"labelIds={Uri.EscapeDataString(query.Label)}",
        };

        if (!string.IsNullOrWhiteSpace(query.Query))
        {
            parameters.Add($"q={Uri.EscapeDataString(query.Query)}");
        }

        if (!string.IsNullOrWhiteSpace(query.PageToken))
        {
            parameters.Add($"pageToken={Uri.EscapeDataString(query.PageToken)}");
        }

        return $"/messages?{string.Join('&', parameters)}";
    }

    /// <summary>The metadata path of one message: the list view headers only.</summary>
    public static string BuildMetadataPath(string id) =>
        $"/messages/{id}?format=metadata&metadataHeaders=From&metadataHeaders=Subject&metadataHeaders=Date";

    /// <summary>
    /// One metadata request per id, at most <see cref="MaxParallelMetadataRequests"/> in flight
    /// (<see cref="Parallel.ForEachAsync{TSource}(IEnumerable{TSource}, ParallelOptions, Func{TSource, CancellationToken, ValueTask})"/>),
    /// and the results stay in the list order (each task writes its own slot).
    /// </summary>
    private async Task<IReadOnlyList<GmailListItem>> FetchMetadataAsync(
        IReadOnlyList<string> ids,
        CancellationToken cancellationToken)
    {
        var items = new GmailListItem[ids.Count];

        await Parallel.ForEachAsync(
                Enumerable.Range(0, ids.Count),
                new ParallelOptions { MaxDegreeOfParallelism = MaxParallelMetadataRequests, CancellationToken = cancellationToken },
                async (index, token) =>
                {
                    var json = await GetAsync(BuildMetadataPath(ids[index]), "get message metadata", token).ConfigureAwait(false);
                    if (json is not null)
                    {
                        items[index] = GmailPayloadMapper.ToListItem(GmailPayloadMapper.ParseMessage(json));
                    }
                })
            .ConfigureAwait(false);

        // A message that vanished between the list and the metadata call is simply left out.
        return items.Where(item => item is not null).ToArray();
    }

    /// <summary>
    /// One GET with the bearer token. A 401 forces one token refresh and one retry; a second 401
    /// means the authorization is unusable (reconnect). Null for a 404.
    /// </summary>
    private async Task<string?> GetAsync(string path, string operation, CancellationToken cancellationToken)
    {
        var token = await GetTokenAsync(cancellationToken).ConfigureAwait(false);
        var (status, json) = await SendAsync(path, token, operation, cancellationToken).ConfigureAwait(false);

        if (status == HttpStatusCode.Unauthorized)
        {
            _logger.LogInformation("Gmail {Operation}: status 401, refreshing the token once.", operation);

            // A rejected refresh token is a reconnect (409), thrown by the token service itself.
            var refreshed = await ForceRefreshTokenAsync(cancellationToken).ConfigureAwait(false);

            (status, json) = await SendAsync(path, refreshed, operation, cancellationToken).ConfigureAwait(false);

            if (status == HttpStatusCode.Unauthorized)
            {
                // The fresh token is rejected too: the connection cannot be used any more.
                throw new GoogleReconnectRequiredException("invalid_token");
            }
        }

        return status switch
        {
            HttpStatusCode.OK => json,
            HttpStatusCode.NotFound => null,
            HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError => throw new GmailUnavailableException(),
            _ => throw new GmailUnavailableException(),
        };
    }

    private async Task<string> GetTokenAsync(CancellationToken cancellationToken)
    {
        await _tokenGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await _tokenService.GetAccessTokenAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _tokenGate.Release();
        }
    }

    private async Task<string> ForceRefreshTokenAsync(CancellationToken cancellationToken)
    {
        await _tokenGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await _tokenService.ForceRefreshAccessTokenAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _tokenGate.Release();
        }
    }

    /// <summary>One GET; returns the status and the body (the body is read but never logged).</summary>
    private async Task<(HttpStatusCode Status, string Body)> SendAsync(
        string path,
        string token,
        string operation,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path.TrimStart('/'));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            using var response = await _httpClient
                .SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken)
                .ConfigureAwait(false);

            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            stopwatch.Stop();

            _logger.LogInformation(
                "Gmail {Operation}: status {Status} in {DurationMs} ms.",
                operation,
                ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture),
                (long)stopwatch.Elapsed.TotalMilliseconds);

            return (response.StatusCode, body);
        }
        catch (HttpRequestException exception)
        {
            stopwatch.Stop();
            _logger.LogWarning("Gmail {Operation}: the endpoint is unreachable after {DurationMs} ms.", operation, (long)stopwatch.Elapsed.TotalMilliseconds);
            throw new GmailUnavailableException(GmailUnavailableException.DefaultMessage, exception);
        }
    }
}
