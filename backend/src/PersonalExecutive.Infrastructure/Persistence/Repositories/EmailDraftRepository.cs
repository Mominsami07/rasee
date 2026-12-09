using Microsoft.EntityFrameworkCore;
using PersonalExecutive.Application.Gmail;
using PersonalExecutive.Domain.Gmail;

namespace PersonalExecutive.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF Core implementation of <see cref="IEmailDraftRepository"/>.
/// <para>
/// <see cref="TryTransitionAsync"/> is one conditional <c>UPDATE ... WHERE id = ... AND status =
/// ...</c> executed directly in the database (<c>ExecuteUpdateAsync</c>): the database decides the
/// winner of a race, so two parallel approves cannot both claim the same draft and Gmail gets at
/// most one <c>POST drafts</c> per draft row.
/// </para>
/// </summary>
public sealed class EmailDraftRepository(AppDbContext dbContext) : IEmailDraftRepository
{
    public Task AddAsync(EmailDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return dbContext.EmailDrafts.AddAsync(draft, cancellationToken).AsTask();
    }

    public Task<EmailDraft?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.EmailDrafts.FirstOrDefaultAsync(draft => draft.Id == id, cancellationToken);

    public async Task<IReadOnlyList<EmailDraft>> ListAsync(EmailDraftStatus? status, CancellationToken cancellationToken) =>
        await dbContext.EmailDrafts
            .AsNoTracking()
            .Where(draft => status == null || draft.Status == status)
            .OrderByDescending(draft => draft.CreatedAtUtc)
            .ThenByDescending(draft => draft.Id)
            .ToListAsync(cancellationToken);

    public async Task<bool> TryTransitionAsync(
        Guid id,
        EmailDraftStatus expected,
        EmailDraftStatus next,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var changed = await dbContext.EmailDrafts
            .Where(draft => draft.Id == id && draft.Status == expected)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(draft => draft.Status, next)
                    .SetProperty(draft => draft.UpdatedAtUtc, now),
                cancellationToken);

        // The tracked copy (if any) is stale now: never let a later save write an old status back.
        foreach (var entry in dbContext.ChangeTracker.Entries<EmailDraft>().Where(entry => entry.Entity.Id == id).ToArray())
        {
            await entry.ReloadAsync(cancellationToken);
        }

        return changed == 1;
    }

    public async Task SetOutcomeAsync(
        Guid id,
        EmailDraftStatus status,
        string? gmailDraftId,
        string? errorCode,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await dbContext.EmailDrafts
            .Where(draft => draft.Id == id)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(draft => draft.Status, status)
                    .SetProperty(draft => draft.GmailDraftId, gmailDraftId)
                    .SetProperty(draft => draft.ErrorCode, errorCode)
                    .SetProperty(draft => draft.UpdatedAtUtc, now),
                cancellationToken);

        foreach (var entry in dbContext.ChangeTracker.Entries<EmailDraft>().Where(entry => entry.Entity.Id == id).ToArray())
        {
            await entry.ReloadAsync(cancellationToken);
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => dbContext.SaveChangesAsync(cancellationToken);
}
