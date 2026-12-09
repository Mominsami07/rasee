using System.Net;
using System.Text;
using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Google;

namespace PersonalExecutive.UnitTests.Calendar;

/// <summary>
/// A stub <see cref="HttpMessageHandler"/> for the Calendar client tests: it records every request
/// (method, URI, authorization header, body) and answers from a queue or by exact path-and-query
/// route. It can also be made to fail with a transport error or a timeout. No network is used.
/// </summary>
internal sealed class CalendarStubHandler : HttpMessageHandler
{
    private readonly Queue<Func<HttpRequestMessage, HttpResponseMessage>> _scripted = new();
    private readonly Dictionary<string, Queue<Func<HttpRequestMessage, HttpResponseMessage>>> _routes = new(StringComparer.Ordinal);

    public List<RecordedCalendarRequest> Requests { get; } = [];

    /// <summary>When set, every request throws this instead of answering.</summary>
    public Exception? TransportFailure { get; set; }

    /// <summary>Answers by exact relative path and query (as the client builds it).</summary>
    public CalendarStubHandler Route(string pathAndQuery, HttpStatusCode status, string body)
    {
        if (!_routes.TryGetValue(pathAndQuery, out var queue))
        {
            queue = new Queue<Func<HttpRequestMessage, HttpResponseMessage>>();
            _routes[pathAndQuery] = queue;
        }

        queue.Enqueue(_ => Json(status, body));
        return this;
    }

    /// <summary>Queues the next answer of the FIFO (used for 401/429/500 sequences).</summary>
    public CalendarStubHandler Enqueue(HttpStatusCode status, string body = "{}")
    {
        _scripted.Enqueue(_ => Json(status, body));
        return this;
    }

    /// <summary>Queues a raw response (for a handler that needs to see the request).</summary>
    public CalendarStubHandler Enqueue(Func<HttpRequestMessage, HttpResponseMessage> response)
    {
        _scripted.Enqueue(response);
        return this;
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add(new RecordedCalendarRequest(request.Method, request.RequestUri!, request.Headers.Authorization?.ToString(), body));

        if (TransportFailure is { } failure)
        {
            throw failure;
        }

        // Routes are written relative to the Calendar base, as the client builds them; the
        // HttpClient's base address only prefixes them.
        var absolutePath = request.RequestUri!.AbsolutePath;
        var marker = absolutePath.IndexOf("/calendar/v3/", StringComparison.Ordinal);
        var key = (marker >= 0 ? absolutePath[(marker + "/calendar/v3/".Length)..] : absolutePath.TrimStart('/'))
                  + request.RequestUri.Query;

        if (_routes.TryGetValue(key, out var route) && route.Count > 0)
        {
            return route.Dequeue()(request);
        }

        if (_scripted.Count > 0)
        {
            return _scripted.Dequeue()(request);
        }

        throw new InvalidOperationException($"The calendar stub has no response for '{request.Method} {request.RequestUri}'.");
    }
}

/// <summary>One request seen by <see cref="CalendarStubHandler"/>.</summary>
internal sealed record RecordedCalendarRequest(HttpMethod Method, Uri Uri, string? Authorization, string? Body);

/// <summary>
/// Scripted <see cref="IGoogleTokenService"/>: a fixed token, counting the forced refreshes so a
/// test can prove "one refresh, one retry".
/// </summary>
internal sealed class CalendarScriptedTokenService : IGoogleTokenService
{
    private readonly Queue<Func<string>> _tokens = new();
    private string? _always;

    public int ForcedRefreshCount { get; private set; }

    public List<string> Calls { get; } = [];

    public CalendarScriptedTokenService Token(string token)
    {
        _tokens.Enqueue(() => token);
        return this;
    }

    public CalendarScriptedTokenService Always(string token)
    {
        _always = token;
        return this;
    }

    public CalendarScriptedTokenService Fail(Exception exception)
    {
        _tokens.Enqueue(() => throw exception);
        return this;
    }

    public Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        Calls.Add("get");
        return Task.FromResult(Next());
    }

    public Task<string> ForceRefreshAccessTokenAsync(CancellationToken cancellationToken)
    {
        Calls.Add("force");
        ForcedRefreshCount++;
        return Task.FromResult(Next());
    }

    private string Next() =>
        _tokens.Count > 0
            ? _tokens.Dequeue()()
            : _always ?? throw new InvalidOperationException("The scripted token service has no queued token.");
}
