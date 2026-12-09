using Npgsql;

namespace PersonalExecutive.IntegrationTests.Infrastructure;

/// <summary>
/// Creates a throwaway PostgreSQL database per test (from <c>TEST_DATABASE_CONNECTION</c>) so
/// tests never share state, and drops it afterwards.
/// </summary>
public sealed class TestDatabase : IAsyncDisposable
{
    private readonly string _adminConnectionString;
    private readonly string _databaseName;

    private TestDatabase(string adminConnectionString, string databaseName, string connectionString)
    {
        _adminConnectionString = adminConnectionString;
        _databaseName = databaseName;
        ConnectionString = connectionString;
    }

    public string ConnectionString { get; }

    public static async Task<TestDatabase> CreateAsync()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable(DatabaseFactAttribute.EnvironmentVariableName);
        if (string.IsNullOrWhiteSpace(baseConnectionString))
        {
            throw new InvalidOperationException($"{DatabaseFactAttribute.EnvironmentVariableName} is not set.");
        }

        var adminBuilder = new NpgsqlConnectionStringBuilder(baseConnectionString) { Database = "postgres" };
        var databaseName = $"personal_executive_test_{Guid.NewGuid():N}";

        await using (var connection = new NpgsqlConnection(adminBuilder.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"", connection);
            await command.ExecuteNonQueryAsync();
        }

        var testBuilder = new NpgsqlConnectionStringBuilder(baseConnectionString) { Database = databaseName };
        return new TestDatabase(adminBuilder.ConnectionString, databaseName, testBuilder.ConnectionString);
    }

    /// <summary>Reads <c>__EFMigrationsHistory</c> directly (empty when the table does not exist).</summary>
    public async Task<IReadOnlyList<string>> GetAppliedMigrationsAsync()
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();

        await using var existsCommand = new NpgsqlCommand(
            "SELECT to_regclass('public.\"__EFMigrationsHistory\"') IS NOT NULL", connection);
        if (await existsCommand.ExecuteScalarAsync() is not true)
        {
            return [];
        }

        var applied = new List<string>();
        await using var command = new NpgsqlCommand("SELECT \"MigrationId\" FROM \"__EFMigrationsHistory\" ORDER BY \"MigrationId\"", connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            applied.Add(reader.GetString(0));
        }

        return applied;
    }

    public async ValueTask DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();

        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)", connection);
        await command.ExecuteNonQueryAsync();
    }
}
