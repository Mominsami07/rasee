using PersonalExecutive.Domain.Google;

namespace PersonalExecutive.Application.Google;

/// <summary>
/// Persistence port for the single <see cref="GoogleConnection"/> row (EF Core in Infrastructure).
/// There is one user, so "the connection" is simply the first row.
/// </summary>
public interface IGoogleConnectionRepository
{
    /// <summary>The stored connection, or null when Google was never connected.</summary>
    Task<GoogleConnection?> GetAsync(CancellationToken cancellationToken);

    /// <summary>Inserts or replaces the single connection row.</summary>
    Task SaveAsync(GoogleConnection connection, CancellationToken cancellationToken);

    /// <summary>Deletes the stored connection (disconnect). Returns false when there was nothing to delete.</summary>
    Task<bool> DeleteAsync(CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
