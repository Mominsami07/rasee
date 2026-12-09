using Microsoft.EntityFrameworkCore;
using Npgsql;
using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Domain.Calendar;

namespace PersonalExecutive.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF Core implementation of <see cref="ICalendarProposalRepository"/>.
/// <para>
/// <see cref="TryTransitionAsync"/> is one conditional <c>UPDATE ... WHERE id = ... AND status =
/// ...</c> executed directly in the database (<c>ExecuteUpdateAsync</c>): the database decides the
/// winner of a race, so two parallel approves cannot both claim the same proposal and Google gets
/// at most one insert per proposal row.
/// </para>
/// <para>
/// The filtered unique index on <c>source_ref</c> (D-016) is translated to
/// <see cref="UniqueConstraintViolationException"/> so a race between two plan-block proposals
/// answers a conflict instead of a 500 (the same pattern as the category names).
/// </para>
/// </summary>
public sealed class CalendarProposalRepository(AppDbContext dbContext) : ICalendarProposalRepository
{
    public Task AddAsync(CalendarEventProposal proposal, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        return dbContext.CalendarEventProposals.AddAsync(proposal, cancellationToken).AsTask();
    }

    public Task<CalendarEventProposal?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.CalendarEventProposals.FirstOrDefaultAsync(proposal => proposal.Id == id, cancellationToken);

    public async Task<IReadOnlyList<CalendarEventProposal>> ListAsync(
        CalendarProposalStatus? status,
        CancellationToken cancellationToken) =>
        await dbContext.CalendarEventProposals
            .AsNoTracking()
            .Where(proposal => status == null || proposal.Status == status)
            .OrderByDescending(proposal => proposal.CreatedAtUtc)
            .ThenByDescending(proposal => proposal.Id)
            .ToListAsync(cancellationToken);

    public Task<CalendarEventProposal?> GetBySourceRefAsync(string sourceRef, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceRef);
        return dbContext.CalendarEventProposals.FirstOrDefaultAsync(proposal => proposal.SourceRef == sourceRef, cancellationToken);
    }

    public async Task<IReadOnlyList<CalendarEventProposal>> ListBySourceRefsAsync(
        IReadOnlyCollection<string> sourceRefs,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sourceRefs);
        if (sourceRefs.Count == 0)
        {
            return [];
        }

        return await dbContext.CalendarEventProposals
            .AsNoTracking()
            .Where(proposal => proposal.SourceRef != null && sourceRefs.Contains(proposal.SourceRef))
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> TryTransitionAsync(
        Guid id,
        CalendarProposalStatus expected,
        CalendarProposalStatus next,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var changed = await dbContext.CalendarEventProposals
            .Where(proposal => proposal.Id == id && proposal.Status == expected)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(proposal => proposal.Status, next)
                    .SetProperty(proposal => proposal.UpdatedAtUtc, now),
                cancellationToken);

        // The tracked copy (if any) is stale now: never let a later save write an old status back.
        foreach (var entry in dbContext.ChangeTracker.Entries<CalendarEventProposal>().Where(entry => entry.Entity.Id == id).ToArray())
        {
            await entry.ReloadAsync(cancellationToken);
        }

        return changed == 1;
    }

    public async Task SetOutcomeAsync(
        Guid id,
        CalendarProposalStatus status,
        string? googleEventId,
        string? htmlLink,
        string? errorCode,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await dbContext.CalendarEventProposals
            .Where(proposal => proposal.Id == id)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(proposal => proposal.Status, status)
                    .SetProperty(proposal => proposal.GoogleEventId, googleEventId)
                    .SetProperty(proposal => proposal.HtmlLink, htmlLink)
                    .SetProperty(proposal => proposal.ErrorCode, errorCode)
                    .SetProperty(proposal => proposal.UpdatedAtUtc, now),
                cancellationToken);

        foreach (var entry in dbContext.ChangeTracker.Entries<CalendarEventProposal>().Where(entry => entry.Entity.Id == id).ToArray())
        {
            await entry.ReloadAsync(cancellationToken);
        }
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsSourceRefUniqueViolation(exception))
        {
            // The filtered unique index on source_ref: one proposal per plan block. Translated so
            // the service answers the same 409 as its explicit check, never a 500.
            DetachRejectedProposals();
            throw new UniqueConstraintViolationException(Configurations.CalendarEventProposalConfiguration.SourceRefUniqueIndex);
        }
    }

    /// <summary>
    /// A rejected insert leaves the entity tracked as added: the next save in the same scope would
    /// retry it and fail again. The losing row never exists, so it is detached.
    /// </summary>
    private void DetachRejectedProposals()
    {
        foreach (var entry in dbContext.ChangeTracker.Entries<CalendarEventProposal>()
                     .Where(entry => entry.State == EntityState.Added)
                     .ToArray())
        {
            entry.State = EntityState.Detached;
        }
    }

    private static bool IsSourceRefUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
        };
}
