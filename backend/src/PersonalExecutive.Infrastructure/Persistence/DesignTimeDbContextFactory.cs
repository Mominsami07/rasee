using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace PersonalExecutive.Infrastructure.Persistence;

/// <summary>
/// Design-time factory used by <c>dotnet ef</c> so migrations can be added, listed and scripted
/// without a running database or a configured application connection string.
/// <para>
/// The connection string is resolved in this order: the <c>ConnectionStrings__Default</c>
/// environment variable, then the API project's user-secrets (<c>ConnectionStrings:Default</c>),
/// then a local, non-secret placeholder (only so the provider can build the model). The value is
/// never logged or printed.
/// </para>
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    /// <summary>The user-secrets id of the API project (<c>PersonalExecutive.Api.csproj</c>).</summary>
    public const string UserSecretsId = "89946bfe-a065-4a38-a061-4066ce881528";

    /// <summary>The configuration key of the connection string.</summary>
    public const string ConnectionStringKey = "ConnectionStrings:Default";

    /// <summary>The environment variable that overrides the user-secrets at design time.</summary>
    public const string ConnectionStringEnvironmentVariable = "ConnectionStrings__Default";

    /// <summary>
    /// Local, non-secret placeholder: only used so the provider can build the model at design time.
    /// </summary>
    public const string DesignTimeConnectionString =
        "Host=127.0.0.1;Port=5432;Database=personal_executive;Username=design_time";

    public AppDbContext CreateDbContext(string[] args)
    {
        var fromEnvironment = Environment.GetEnvironmentVariable(ConnectionStringEnvironmentVariable);
        var fromUserSecrets = ReadUserSecrets();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(Resolve(fromEnvironment, fromUserSecrets))
            .Options;

        return new AppDbContext(options);
    }

    /// <summary>
    /// The connection string to use: the environment variable, else the user-secrets value, else the
    /// placeholder (a blank value counts as absent). Pure, so the order is unit tested.
    /// </summary>
    public static string Resolve(string? fromEnvironment, string? fromUserSecrets)
    {
        if (!string.IsNullOrWhiteSpace(fromEnvironment))
        {
            return fromEnvironment;
        }

        return string.IsNullOrWhiteSpace(fromUserSecrets) ? DesignTimeConnectionString : fromUserSecrets;
    }

    /// <summary>The API project's user-secrets value, or null when it is not set (never logged).</summary>
    private static string? ReadUserSecrets() =>
        new ConfigurationBuilder()
            .AddUserSecrets(UserSecretsId)
            .Build()[ConnectionStringKey];
}
