using PersonalExecutive.Application.Assistant;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Domain.Assistant;

namespace PersonalExecutive.UnitTests.Assistant;

/// <summary>In-memory <see cref="IAssistantActionRepository"/> for service tests.</summary>
internal sealed class FakeAssistantActionRepository : IAssistantActionRepository
{
    public List<AssistantAction> Items { get; } = [];

    public Task AddAsync(AssistantAction action, CancellationToken cancellationToken)
    {
        Items.Add(action);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<AssistantAction>> ListByConversationAsync(Guid conversationId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AssistantAction>>(
            Items.Where(item => item.ConversationId == conversationId).OrderByDescending(item => item.CreatedAtUtc).ToArray());

    public Task<IReadOnlyList<AssistantAction>> ListRecentByConversationAsync(Guid conversationId, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AssistantAction>>(
            Items.Where(item => item.ConversationId == conversationId)
                .OrderByDescending(item => item.CreatedAtUtc)
                .Take(limit)
                .ToArray());

    public Task<AssistantAction?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Items.FirstOrDefault(item => item.Id == id));

    public Task<bool> TryTransitionAsync(
        Guid id,
        AssistantActionStatus expected,
        AssistantActionStatus next,
        DateTimeOffset decidedAtUtc,
        CancellationToken cancellationToken)
    {
        var action = Items.FirstOrDefault(item => item.Id == id);
        if (action is null || action.Status != expected)
        {
            return Task.FromResult(false);
        }

        action.Status = next;
        action.DecidedAtUtc = decidedAtUtc;
        return Task.FromResult(true);
    }

    public Task SetResultAsync(Guid id, string? resultJson, string? errorsJson, CancellationToken cancellationToken)
    {
        var action = Items.FirstOrDefault(item => item.Id == id);
        if (action is not null)
        {
            action.Result = resultJson;
            action.Errors = errorsJson;
        }

        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>Collecting <see cref="IAuditLog"/> for service tests.</summary>
internal sealed class FakeAuditLog : IAuditLog
{
    public List<AuditEntry> Entries { get; } = [];

    public Task RecordAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        Entries.Add(entry);
        return Task.CompletedTask;
    }
}
