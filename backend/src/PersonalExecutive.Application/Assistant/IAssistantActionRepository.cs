using PersonalExecutive.Domain.Assistant;

namespace PersonalExecutive.Application.Assistant;

/// <summary>
/// Persistence port for <see cref="AssistantAction"/> rows (one per tool call). Implemented with EF
/// Core in Infrastructure.
/// <para>
/// <see cref="TryTransitionAsync"/> is the single-use gate of an approval: it changes an action
/// only if its current status is the expected one, in one atomic statement, so a second approve
/// (or an approve after reject, even from two parallel requests) changes nothing and the tool runs
/// at most once.
/// </para>
/// </summary>
public interface IAssistantActionRepository
{
    Task AddAsync(AssistantAction action, CancellationToken cancellationToken);

    /// <summary>All actions of a conversation, newest first.</summary>
    Task<IReadOnlyList<AssistantAction>> ListByConversationAsync(Guid conversationId, CancellationToken cancellationToken);

    /// <summary>The most recent actions of a conversation (for the model's context), newest first.</summary>
    Task<IReadOnlyList<AssistantAction>> ListRecentByConversationAsync(Guid conversationId, int limit, CancellationToken cancellationToken);

    Task<AssistantAction?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Atomically moves one action from <paramref name="expected"/> to <paramref name="next"/> and
    /// stamps <paramref name="decidedAtUtc"/>; returns false when it was no longer in
    /// <paramref name="expected"/> (already approved, rejected or not found).
    /// </summary>
    Task<bool> TryTransitionAsync(
        Guid id,
        AssistantActionStatus expected,
        AssistantActionStatus next,
        DateTimeOffset decidedAtUtc,
        CancellationToken cancellationToken);

    /// <summary>Stores the sanitized result/errors of the action after execution (never changes its status).</summary>
    Task SetResultAsync(
        Guid id,
        string? resultJson,
        string? errorsJson,
        CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
