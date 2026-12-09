namespace PersonalExecutive.IntegrationTests.Infrastructure;

/// <summary>
/// <c>[Fact]</c> that skips with an explicit message when <c>TEST_DATABASE_CONNECTION</c> is unset.
/// </summary>
public sealed class DatabaseFactAttribute : FactAttribute
{
    public const string EnvironmentVariableName = "TEST_DATABASE_CONNECTION";

    public DatabaseFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(EnvironmentVariableName)))
        {
            Skip = $"{EnvironmentVariableName} is not set: this DB-dependent test was skipped. " +
                   "Set it to a PostgreSQL connection string (for example the docker compose database) to run it.";
        }
    }
}
