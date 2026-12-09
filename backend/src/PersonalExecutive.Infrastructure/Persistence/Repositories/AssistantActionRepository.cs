using Microsoft.EntityFrameworkCore;
using PersonalExecutive.Application.Assistant;
using PersonalExecutive.Domain.Assistant;

namespace PersonalExecutive.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF Core implementation of <see cref="IAssistantActionRepository"/>.
/// <para>
/// <see cref="TryTransitionAsync"/> is one conditional <c>UPDATE ... WHERE id = ... AND status =
/// ...</c> executed directly in the database: the row is only changed by whichever request wins,
/// so two parallel approves cannot both claim the same action (no read-then-write race, no
/// concurrency token needed).
/// </para>
/// </summary>
public sealed class AssistantActionRepository(AppDbContext dbContext) : IAssistantActionRepository
{
    public Task AddAsync(AssistantAction action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        return dbContext.AssistantActions.AddAsync(action, cancellationToken).AsTask();
    }

    public async Task<IReadOnlyList<AssistantAction>> ListByConversationAsync(Guid conversationId, CancellationToken cancellationToken) =>
        await dbContext.AssistantActions
            .AsNoTracking()
            .Where(action => action.ConversationId == conversationId)
            .OrderByDescending(action => action.CreatedAtUtc)
            .ThenByDescending(action => action.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<AssistantAction>> ListRecentByConversationAsync(
        Guid conversationId,
        int limit,
        CancellationToken cancellationToken) =>
        await dbContext.AssistantActions
            .AsNoTracking()
            .Where(action => action.ConversationId == conversationId)
            .OrderByDescending(action => action.CreatedAtUtc)
            .ThenByDescending(action => action.Id)
            .Take(Math.Max(1, limit))
            .ToListAsync(cancellationToken);

    public Task<AssistantAction?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.AssistantActions.FirstOrDefaultAsync(action => action.Id == id, cancellationToken);

    public async Task<bool> TryTransitionAsync(
        Guid id,
        AssistantActionStatus expected,
        AssistantActionStatus next,
        DateTimeOffset decidedAtUtc,
        CancellationToken cancellationToken)
    {
        // ExecuteUpdate is a single SQL statement: the database decides the winner of a race.
        var changed = await dbContext.AssistantActions
            .Where(action => action.Id == id && action.Status == expected)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(action => action.Status, next)
                    .SetProperty(action => action.DecidedAtUtc, decidedAtUtc),
                cancellationToken);

        // The tracked copy (if any) is stale now: never let a later save write an old status back.
        foreach (var entry in dbContext.ChangeTracker.Entries<AssistantAction>().Where(entry => entry.Entity.Id == id).ToArray())
        {
            await entry.ReloadAsync(cancellationToken);
        }

        return changed == 1;
    }

    public async Task SetResultAsync(Guid id, string? resultJson, string? errorsJson, CancellationToken cancellationToken)
    {
        await dbContext.AssistantActions
            .Where(action => action.Id == id)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(action => action.Result, resultJson)
                    .SetProperty(action => action.Errors, errorsJson),
                cancellationToken);

        foreach (var entry in dbContext.ChangeTracker.Entries<AssistantAction>().Where(entry => entry.Entity.Id == id).ToArray())
        {
            await entry.ReloadAsync(cancellationToken);
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => dbContext.SaveChangesAsync(cancellationToken);
}
