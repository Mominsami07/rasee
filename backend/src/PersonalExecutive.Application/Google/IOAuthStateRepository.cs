using PersonalExecutive.Domain.Google;

namespace PersonalExecutive.Application.Google;

/// <summary>Persistence port for pending OAuth states (EF Core in Infrastructure).</summary>
public interface IOAuthStateRepository
{
    Task AddAsync(OAuthState state, CancellationToken cancellationToken);

    Task<OAuthState?> FindAsync(string state, CancellationToken cancellationToken);

    /// <summary>
    /// Atomically sets <c>used = true</c> only if the state exists, is unused and not expired
    /// (<c>UPDATE ... WHERE state = ... AND used = false AND expires_at_utc &gt; now</c>). Returns
    /// false when the callback lost: a replayed, unknown or expired state never exchanges a code.
    /// </summary>
    Task<bool> TryMarkUsedAsync(string state, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Deletes states that expired before <paramref name="before"/> (housekeeping on start).</summary>
    Task<int> DeleteExpiredAsync(DateTimeOffset before, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
