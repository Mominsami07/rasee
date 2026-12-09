using System.Net;
using System.Text;

namespace PersonalExecutive.UnitTests.Assistant;

/// <summary>
/// A stub <see cref="HttpMessageHandler"/> for the SubQ provider tests: it records every request
/// (method, URI, headers and body) and answers with scripted responses. No network is used.
/// </summary>
internal sealed class StubHttpMessageHandler : HttpMessageHandler
{
    private readonly Queue<Func<HttpRequestMessage, HttpResponseMessage>> _responses = new();

    public List<RecordedRequest> Requests { get; } = [];

    public int CallCount => Requests.Count;

    /// <summary>Queues one response (status, body, optional x-request-id).</summary>
    public StubHttpMessageHandler Enqueue(HttpStatusCode status, string body, string? requestId = null)
    {
        _responses.Enqueue(_ =>
        {
            var response = new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
            if (requestId is not null)
            {
                response.Headers.TryAddWithoutValidation("x-request-id", requestId);
            }

            return response;
        });
        return this;
    }

    /// <summary>Queues a handler that throws (network failure or timeout).</summary>
    public StubHttpMessageHandler EnqueueException(Exception exception)
    {
        _responses.Enqueue(_ => throw exception);
        return this;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add(new RecordedRequest(
            request.Method,
            request.RequestUri!,
            request.Headers.Authorization?.ToString(),
            body));

        if (_responses.Count == 0)
        {
            throw new InvalidOperationException("The stub handler has no queued response.");
        }

        return _responses.Dequeue()(request);
    }
}

/// <summary>One request seen by <see cref="StubHttpMessageHandler"/>.</summary>
internal sealed record RecordedRequest(HttpMethod Method, Uri Uri, string? Authorization, string Body);
