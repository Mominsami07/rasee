using Microsoft.EntityFrameworkCore;
using PersonalExecutive.IntegrationTests.Infrastructure;
using PersonalExecutive.Infrastructure.Persistence;

namespace PersonalExecutive.IntegrationTests;

public sealed class MigrationsTests
{
    [DatabaseFact]
    public async Task Migrations_apply_on_an_empty_database_and_history_contains_InitialCreate()
    {
        await using var database = await TestDatabase.CreateAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(database.ConnectionString)
            .Options;
        await using (var context = new AppDbContext(options))
        {
            await context.Database.MigrateAsync();
        }

        var applied = await database.GetAppliedMigrationsAsync();
        Assert.Contains(applied, migration => migration.EndsWith("_InitialCreate", StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task MigrateOnStartup_true_applies_pending_migrations_at_startup_and_logs_it()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var factory = new ApiFactory(database.ConnectionString, migrateOnStartup: true);

        // Creating the client starts the host, which runs the migration runner.
        using (var client = factory.CreateClient())
        {
            using var response = await client.GetAsync("/health/live");
            Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        }

        var applied = await database.GetAppliedMigrationsAsync();
        Assert.Contains(applied, migration => migration.EndsWith("_InitialCreate", StringComparison.Ordinal));
        Assert.Contains(factory.Logs.Entries, entry =>
            entry.Category.StartsWith("PersonalExecutive.Api.Migrations.MigrationRunner", StringComparison.Ordinal) &&
            entry.Message.Contains("Applied database migration(s)", StringComparison.Ordinal) &&
            entry.Message.Contains("InitialCreate", StringComparison.Ordinal));
    }
}
