using System.Net;
using System.Text;

namespace PersonalExecutive.IntegrationTests.Infrastructure;

/// <summary>
/// A stub <see cref="HttpMessageHandler"/> for API tests: it answers the Google token/revoke calls
/// from a queue, so no test ever reaches the network, and records how many calls it saw.
/// <para>
/// A test that makes more than one kind of call (the Gmail list and the profile) routes them by
/// path (<see cref="EnqueueForPath"/>) instead of sharing one FIFO queue, so it does not depend on
/// the order the service makes its requests in. Once any path route exists, every request must
/// match one, and a request with nothing queued for its path fails with the path in the message.
/// </para>
/// </summary>
public sealed class StubHttpMessageHandler : HttpMessageHandler
{
    private readonly Queue<Func<HttpRequestMessage, HttpResponseMessage>> _responses = new();
    private readonly Dictionary<string, Queue<Func<HttpRequestMessage, HttpResponseMessage>>> _routes = new(StringComparer.Ordinal);

    public int CallCount { get; private set; }

    public List<(HttpMethod Method, Uri Uri, string Body)> Requests { get; } = [];

    /// <summary>Queues the next answer of the FIFO queue (used by the token stub).</summary>
    public StubHttpMessageHandler Enqueue(HttpStatusCode status, string body)
    {
        _responses.Enqueue(_ => new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        });
        return this;
    }

    /// <summary>
    /// Queues the next answer for every request whose path ends with <paramref name="pathSuffix"/>
    /// (for example <c>/profile</c> or <c>/messages</c>). The longest matching suffix wins.
    /// </summary>
    public StubHttpMessageHandler EnqueueForPath(string pathSuffix, HttpStatusCode status, string body)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pathSuffix);

        if (!_routes.TryGetValue(pathSuffix, out var queue))
        {
            queue = new Queue<Func<HttpRequestMessage, HttpResponseMessage>>();
            _routes[pathSuffix] = queue;
        }

        queue.Enqueue(_ => new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        });
        return this;
    }

    /// <summary>How many requests this stub answered for a path suffix (0 when none was made).</summary>
    public int RequestCountForPath(string pathSuffix) =>
        Requests.Count(request => request.Uri.AbsolutePath.EndsWith(pathSuffix, StringComparison.Ordinal));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        CallCount++;
        Requests.Add((
            request.Method,
            request.RequestUri!,
            request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken)));

        var path = request.RequestUri!.AbsolutePath;
        var route = _routes.Keys
            .Where(key => path.EndsWith(key, StringComparison.Ordinal))
            .OrderByDescending(key => key.Length)
            .FirstOrDefault();

        if (route is not null)
        {
            var queue = _routes[route];
            if (queue.Count == 0)
            {
                throw new InvalidOperationException(
                    $"The stub handler has no queued response for '{request.Method} {path}' (path route '{route}').");
            }

            return queue.Dequeue()(request);
        }

        if (_routes.Count > 0)
        {
            throw new InvalidOperationException(
                $"The stub handler has no queued response for '{request.Method} {path}': no path route matches.");
        }

        if (_responses.Count == 0)
        {
            throw new InvalidOperationException(
                $"The stub handler has no queued response for '{request.Method} {path}'.");
        }

        return _responses.Dequeue()(request);
    }
}
