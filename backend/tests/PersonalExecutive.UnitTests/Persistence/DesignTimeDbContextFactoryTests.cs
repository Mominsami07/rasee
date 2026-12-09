using PersonalExecutive.Infrastructure.Persistence;

namespace PersonalExecutive.UnitTests.Persistence;

/// <summary>
/// The design-time connection string order (B-002): the environment variable wins, then the API's
/// user-secrets value, then the non-secret placeholder. No file, no database.
/// </summary>
public sealed class DesignTimeDbContextFactoryTests
{
    [Fact]
    public void The_environment_variable_wins_over_user_secrets()
    {
        Assert.Equal(
            "Host=env;Database=env_db",
            DesignTimeDbContextFactory.Resolve("Host=env;Database=env_db", "Host=secrets;Database=secrets_db"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void User_secrets_are_used_when_the_environment_variable_is_empty(string? fromEnvironment)
    {
        Assert.Equal(
            "Host=secrets;Database=secrets_db",
            DesignTimeDbContextFactory.Resolve(fromEnvironment, "Host=secrets;Database=secrets_db"));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("   ", "   ")]
    [InlineData(null, "  ")]
    public void The_placeholder_is_used_when_both_are_empty(string? fromEnvironment, string? fromUserSecrets)
    {
        Assert.Equal(DesignTimeDbContextFactory.DesignTimeConnectionString, DesignTimeDbContextFactory.Resolve(fromEnvironment, fromUserSecrets));
    }
}
