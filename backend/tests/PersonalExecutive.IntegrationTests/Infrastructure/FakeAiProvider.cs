using PersonalExecutive.Application.Assistant;

namespace PersonalExecutive.IntegrationTests.Infrastructure;

/// <summary>
/// Scripted <see cref="IAiProvider"/> for API tests: each call returns the next queued reply or
/// throws the next queued failure. It never uses the network. The requests it saw are kept so a
/// test can check what the API sent.
/// </summary>
public sealed class FakeAiProvider : IAiProvider
{
    private readonly Queue<Func<AiResponse>> _script = new();

    public List<AiRequest> Requests { get; } = [];

    public AiProviderStatus Status { get; set; } = new(true, "subq-savant-1.4", null);

    public FakeAiProvider Respond(string content)
    {
        _script.Enqueue(() => new AiResponse(content, [], "stop", new AiUsage(10, 2, 0)));
        return this;
    }

    public FakeAiProvider RespondWithToolCalls(params AiToolCall[] toolCalls)
    {
        _script.Enqueue(() => new AiResponse(null, toolCalls, "tool_calls", new AiUsage(10, 2, 0)));
        return this;
    }

    /// <summary>Queues a reply computed from the request (for tests that must answer per round).</summary>
    public FakeAiProvider RespondWith(Func<AiRequest, AiResponse> reply)
    {
        _script.Enqueue(() => reply(Requests[^1]));
        return this;
    }

    public FakeAiProvider Fail(AiProviderFailureKind kind)
    {
        _script.Enqueue(() => throw new AiProviderException(kind, AiProviderException.MessageFor(kind)));
        return this;
    }

    public Task<AiResponse> CompleteAsync(AiRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        if (_script.Count == 0)
        {
            throw new InvalidOperationException("The fake AI provider has no queued reply.");
        }

        return Task.FromResult(_script.Dequeue()());
    }
}
