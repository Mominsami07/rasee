using PersonalExecutive.Application.Assistant;
using PersonalExecutive.Domain.Assistant;

namespace PersonalExecutive.UnitTests.Assistant;

/// <summary>In-memory <see cref="IConversationRepository"/> for service tests.</summary>
internal sealed class FakeConversationRepository : IConversationRepository
{
    public List<Conversation> Items { get; } = [];

    public int SaveCount { get; private set; }

    public Task<IReadOnlyList<Conversation>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Conversation>>(
            Items.OrderByDescending(conversation => conversation.UpdatedAtUtc).ToArray());

    public Task<Conversation?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Items.FirstOrDefault(conversation => conversation.Id == id));

    public Task AddAsync(Conversation conversation, CancellationToken cancellationToken)
    {
        Items.Add(conversation);
        return Task.CompletedTask;
    }

    public void Remove(Conversation conversation) => Items.Remove(conversation);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.CompletedTask;
    }
}

/// <summary>Scripted <see cref="IAiProvider"/>: returns fixed replies or throws a chosen failure.</summary>
internal sealed class ScriptedAiProvider : IAiProvider
{
    private readonly Queue<Func<AiResponse>> _script = new();

    public List<AiRequest> Requests { get; } = [];

    public AiProviderStatus Status { get; set; } = new(true, "subq-savant-1.4", null);

    public ScriptedAiProvider Respond(string? content, params AiToolCall[] toolCalls)
    {
        _script.Enqueue(() => new AiResponse(
            content,
            toolCalls,
            toolCalls.Length > 0 ? "tool_calls" : "stop",
            new AiUsage(1, 1, 0)));
        return this;
    }

    public ScriptedAiProvider Fail(AiProviderFailureKind kind)
    {
        _script.Enqueue(() => throw new AiProviderException(kind, AiProviderException.MessageFor(kind)));
        return this;
    }

    public Task<AiResponse> CompleteAsync(AiRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.FromResult(_script.Dequeue()());
    }
}
