using PersonalExecutive.Domain.Assistant;

namespace PersonalExecutive.Application.Assistant;

/// <summary>
/// Persistence port for conversations and their messages. Implemented with EF Core in
/// Infrastructure. Messages are always returned in sequence order.
/// </summary>
public interface IConversationRepository
{
    /// <summary>Conversations ordered by last change, most recent first (without messages).</summary>
    Task<IReadOnlyList<Conversation>> ListAsync(CancellationToken cancellationToken);

    /// <summary>A conversation with all its messages in order, or null.</summary>
    Task<Conversation?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task AddAsync(Conversation conversation, CancellationToken cancellationToken);

    void Remove(Conversation conversation);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
