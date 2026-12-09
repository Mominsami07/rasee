using Microsoft.Extensions.Options;
using PersonalExecutive.Api.Configuration;
using PersonalExecutive.Api.Migrations;
using PersonalExecutive.UnitTests.TestDoubles;

namespace PersonalExecutive.UnitTests.Migrations;

public sealed class MigrationRunnerTests
{
    private sealed class FakeMigrator(IReadOnlyList<string> pending) : IDatabaseMigrator
    {
        public int MigrateCalls { get; private set; }

        public Task<IReadOnlyList<string>> GetPendingMigrationsAsync(CancellationToken cancellationToken) =>
            Task.FromResult(pending);

        public Task MigrateAsync(CancellationToken cancellationToken)
        {
            MigrateCalls++;
            return Task.CompletedTask;
        }
    }

    private static MigrationRunner CreateRunner(IDatabaseMigrator migrator, bool migrateOnStartup, TestLogger<MigrationRunner> logger) =>
        new(migrator, Options.Create(new DatabaseOptions { MigrateOnStartup = migrateOnStartup }), logger);

    [Fact]
    public async Task Does_not_migrate_when_migrate_on_startup_is_false_and_logs_the_skip()
    {
        var migrator = new FakeMigrator(["20261208035040_InitialCreate"]);
        var logger = new TestLogger<MigrationRunner>();
        var runner = CreateRunner(migrator, migrateOnStartup: false, logger);

        await runner.RunAsync();

        Assert.Equal(0, migrator.MigrateCalls);
        var message = Assert.Single(logger.Messages);
        Assert.Contains("not applied automatically", message, StringComparison.Ordinal);
        Assert.Contains(DatabaseOptions.MigrateOnStartupKey, message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Applies_pending_migrations_when_migrate_on_startup_is_true_and_logs_them()
    {
        var migrator = new FakeMigrator(["20261208035040_InitialCreate"]);
        var logger = new TestLogger<MigrationRunner>();
        var runner = CreateRunner(migrator, migrateOnStartup: true, logger);

        await runner.RunAsync();

        Assert.Equal(1, migrator.MigrateCalls);
        Assert.Contains(logger.Messages, message =>
            message.Contains("Applied database migration(s)", StringComparison.Ordinal) &&
            message.Contains("20261208035040_InitialCreate", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Does_not_migrate_when_there_are_no_pending_migrations()
    {
        var migrator = new FakeMigrator([]);
        var logger = new TestLogger<MigrationRunner>();
        var runner = CreateRunner(migrator, migrateOnStartup: true, logger);

        await runner.RunAsync();

        Assert.Equal(0, migrator.MigrateCalls);
        Assert.Contains(logger.Messages, message => message.Contains("no pending migrations", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Does_not_log_applied_migrations_when_migration_fails()
    {
        var migrator = new FailingMigrator();
        var logger = new TestLogger<MigrationRunner>();
        var runner = CreateRunner(migrator, migrateOnStartup: true, logger);

        await Assert.ThrowsAsync<InvalidOperationException>(() => runner.RunAsync());

        Assert.DoesNotContain(logger.Messages, message => message.Contains("Applied database migration(s)", StringComparison.Ordinal));
    }

    private sealed class FailingMigrator : IDatabaseMigrator
    {
        public Task<IReadOnlyList<string>> GetPendingMigrationsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>(["20261208035040_InitialCreate"]);

        public Task MigrateAsync(CancellationToken cancellationToken) =>
            throw new InvalidOperationException("database unavailable");
    }
}
