using Microsoft.EntityFrameworkCore;
using PersonalExecutive.Application.Google;
using PersonalExecutive.Domain.Google;

namespace PersonalExecutive.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF Core implementation of <see cref="IOAuthStateRepository"/>.
/// <para>
/// <see cref="TryMarkUsedAsync"/> is one conditional <c>UPDATE ... WHERE state = ... AND used = false
/// AND expires_at_utc &gt; now</c>: the database decides, so a replayed or raced callback can never
/// claim a state twice (no read-then-write race).
/// </para>
/// </summary>
public sealed class OAuthStateRepository(AppDbContext dbContext) : IOAuthStateRepository
{
    public Task AddAsync(OAuthState state, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(state);
        return dbContext.OAuthStates.AddAsync(state, cancellationToken).AsTask();
    }

    public Task<OAuthState?> FindAsync(string state, CancellationToken cancellationToken) =>
        dbContext.OAuthStates
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.State == state, cancellationToken);

    public async Task<bool> TryMarkUsedAsync(string state, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var changed = await dbContext.OAuthStates
            .Where(candidate => candidate.State == state && !candidate.Used && candidate.ExpiresAtUtc > now)
            .ExecuteUpdateAsync(setters => setters.SetProperty(candidate => candidate.Used, true), cancellationToken);

        // A tracked copy would otherwise still say used = false.
        foreach (var entry in dbContext.ChangeTracker.Entries<OAuthState>().Where(entry => entry.Entity.State == state).ToArray())
        {
            entry.State = EntityState.Detached;
        }

        return changed == 1;
    }

    public Task<int> DeleteExpiredAsync(DateTimeOffset before, CancellationToken cancellationToken) =>
        dbContext.OAuthStates
            .Where(state => state.ExpiresAtUtc < before)
            .ExecuteDeleteAsync(cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => dbContext.SaveChangesAsync(cancellationToken);
}
