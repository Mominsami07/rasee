using System.Net;
using System.Text;
using PersonalExecutive.Application.Google;

namespace PersonalExecutive.UnitTests.Gmail;

/// <summary>
/// A stub <see cref="HttpMessageHandler"/> for the Gmail client tests: it records every request
/// (method, URI, authorization header) and answers with scripted responses keyed by the request
/// path. It also tracks how many requests run at the same time, so a test can prove the list
/// metadata fetches are bounded. No network is used.
/// </summary>
internal sealed class GmailStubHandler : HttpMessageHandler
{
    private readonly Dictionary<string, Func<HttpRequestMessage, HttpResponseMessage>> _routes = new(StringComparer.Ordinal);
    private readonly Queue<ScriptedResponse> _scripted = new();
    private int _inFlight;
    private readonly object _gate = new();

    public List<RecordedGmailRequest> Requests { get; } = [];

    /// <summary>The highest number of requests that were in flight together.</summary>
    public int MaxConcurrency { get; private set; }

    /// <summary>How long a request stays in flight (so overlaps are observable).</summary>
    public TimeSpan Delay { get; set; } = TimeSpan.FromMilliseconds(5);

    /// <summary>Answers by exact request URI (path and query), or falls through to the scripted statuses.</summary>
    public GmailStubHandler Route(string uri, HttpStatusCode status, string body)
    {
        _routes[uri] = _ => new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        return this;
    }

    /// <summary>Answers the next request with this status (used for the 401/404/429/500 cases).</summary>
    public GmailStubHandler Enqueue(HttpStatusCode status, string body = "{}")
    {
        _scripted.Enqueue(new ScriptedResponse(status, body));
        return this;
    }

    private sealed record ScriptedResponse(HttpStatusCode Status, string Body);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _inFlight++;
            MaxConcurrency = Math.Max(MaxConcurrency, _inFlight);
        }

        try
        {
            Requests.Add(new RecordedGmailRequest(
                request.Method,
                request.RequestUri!,
                request.Headers.Authorization?.ToString(),
                request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken)));

            await Task.Delay(Delay, cancellationToken);

            var uri = request.RequestUri!.PathAndQuery;

            // Routes are written relative to the Gmail base, as the client does; the HttpClient's
            // base address only prefixes them.
            var relative = request.RequestUri.AbsolutePath[(request.RequestUri.AbsolutePath.IndexOf("/gmail/v1/users/me/", StringComparison.Ordinal) + "/gmail/v1/users/me".Length)..];
            var key = relative + request.RequestUri.Query;

            if (_routes.TryGetValue(key, out var route))
            {
                return route(request);
            }

            if (_scripted.Count > 0)
            {
                var scripted = _scripted.Dequeue();
                return new HttpResponseMessage(scripted.Status)
                {
                    Content = new StringContent(scripted.Body, Encoding.UTF8, "application/json"),
                };
            }

            throw new InvalidOperationException($"The Gmail stub has no response for '{request.Method} {uri}'.");
        }
        finally
        {
            lock (_gate)
            {
                _inFlight--;
            }
        }
    }
}

/// <summary>One request seen by <see cref="GmailStubHandler"/>.</summary>
internal sealed record RecordedGmailRequest(HttpMethod Method, Uri Uri, string? Authorization, string? Body = null);

/// <summary>
/// Scripted <see cref="IGoogleTokenService"/>: hands out the queued tokens (or the queued failure),
/// and counts the normal and forced refreshes so a test can prove "one refresh, one retry".
/// </summary>
internal sealed class ScriptedTokenService : IGoogleTokenService
{
    private readonly Queue<Func<string>> _tokens = new();

    public int ForcedRefreshCount { get; private set; }

    public List<string> Calls { get; } = [];

    public ScriptedTokenService Token(string token)
    {
        _tokens.Enqueue(() => token);
        return this;
    }

    /// <summary>Answers any number of calls with this token (the common case of a test).</summary>
    public ScriptedTokenService Always(string token)
    {
        _tokens.Enqueue(() => token);
        _always = token;
        return this;
    }

    private string? _always;

    public ScriptedTokenService Fail(Exception exception)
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
