using Microsoft.EntityFrameworkCore;
using PersonalExecutive.Application.Google;
using PersonalExecutive.Domain.Google;

namespace PersonalExecutive.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF Core implementation of <see cref="IGoogleConnectionRepository"/>: one user, so the connection
/// is the first (and only) row.
/// </summary>
public sealed class GoogleConnectionRepository(AppDbContext dbContext) : IGoogleConnectionRepository
{
    public Task<GoogleConnection?> GetAsync(CancellationToken cancellationToken) =>
        dbContext.GoogleConnections
            .OrderBy(connection => connection.ConnectedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task SaveAsync(GoogleConnection connection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);

        var existing = await dbContext.GoogleConnections
            .FirstOrDefaultAsync(candidate => candidate.Id == connection.Id, cancellationToken);

        if (existing is null)
        {
            await dbContext.GoogleConnections.AddAsync(connection, cancellationToken);
            return;
        }

        dbContext.Entry(existing).CurrentValues.SetValues(connection);
    }

    public async Task<bool> DeleteAsync(CancellationToken cancellationToken)
    {
        var deleted = await dbContext.GoogleConnections.ExecuteDeleteAsync(cancellationToken);

        // Never let a tracked copy write a deleted row back.
        foreach (var entry in dbContext.ChangeTracker.Entries<GoogleConnection>().ToArray())
        {
            entry.State = EntityState.Detached;
        }

        return deleted > 0;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => dbContext.SaveChangesAsync(cancellationToken);
}
