using Microsoft.EntityFrameworkCore;
using PersonalExecutive.Application.Assistant;
using PersonalExecutive.Domain.Assistant;

namespace PersonalExecutive.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF Core implementation of <see cref="IConversationRepository"/>. Messages are loaded in
/// sequence order; the list is ordered by last change (most recent first).
/// </summary>
public sealed class ConversationRepository(AppDbContext dbContext) : IConversationRepository
{
    public async Task<IReadOnlyList<Conversation>> ListAsync(CancellationToken cancellationToken) =>
        await dbContext.Conversations
            .AsNoTracking()
            .OrderByDescending(conversation => conversation.UpdatedAtUtc)
            .ThenBy(conversation => conversation.Id)
            .ToListAsync(cancellationToken);

    public Task<Conversation?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Conversations
            .Include(conversation => conversation.Messages.OrderBy(message => message.Sequence))
            .FirstOrDefaultAsync(conversation => conversation.Id == id, cancellationToken);

    public Task AddAsync(Conversation conversation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        return dbContext.Conversations.AddAsync(conversation, cancellationToken).AsTask();
    }

    public void Remove(Conversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        dbContext.Conversations.Remove(conversation);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => dbContext.SaveChangesAsync(cancellationToken);
}
