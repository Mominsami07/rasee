using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PersonalExecutive.Api.Configuration;
using PersonalExecutive.Infrastructure.Persistence;

namespace PersonalExecutive.Api.Migrations;

/// <summary>Thin seam over EF Core so <see cref="MigrationRunner"/> can be unit tested.</summary>
public interface IDatabaseMigrator
{
    Task<IReadOnlyList<string>> GetPendingMigrationsAsync(CancellationToken cancellationToken);

    Task MigrateAsync(CancellationToken cancellationToken);
}

public sealed class EfDatabaseMigrator(AppDbContext dbContext) : IDatabaseMigrator
{
    public async Task<IReadOnlyList<string>> GetPendingMigrationsAsync(CancellationToken cancellationToken)
    {
        var pending = await dbContext.Database.GetPendingMigrationsAsync(cancellationToken);
        return pending.ToList();
    }

    public Task MigrateAsync(CancellationToken cancellationToken) =>
        dbContext.Database.MigrateAsync(cancellationToken);
}

/// <summary>
/// Applies pending migrations at startup only when <c>Database:MigrateOnStartup</c> is true, and
/// logs whether migrations were applied or skipped. The applied list is logged only after
/// EF Core returns successfully.
/// </summary>
public sealed class MigrationRunner(
    IDatabaseMigrator migrator,
    IOptions<DatabaseOptions> options,
    ILogger<MigrationRunner> logger)
{
    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        if (!options.Value.MigrateOnStartup)
        {
            logger.LogInformation(
                "Database migrations are not applied automatically ({Key} is false). Run 'dotnet ef database update' to apply them.",
                DatabaseOptions.MigrateOnStartupKey);
            return;
        }

        var pending = await migrator.GetPendingMigrationsAsync(cancellationToken);
        if (pending.Count == 0)
        {
            logger.LogInformation("Database migrations were checked: no pending migrations.");
            return;
        }

        logger.LogInformation(
            "Applying {PendingMigrationCount} pending database migration(s): {PendingMigrations}",
            pending.Count,
            string.Join(", ", pending));

        await migrator.MigrateAsync(cancellationToken);

        logger.LogInformation(
            "Applied database migration(s): {AppliedMigrations}",
            string.Join(", ", pending));
    }
}
