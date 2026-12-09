using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PersonalExecutive.Api.Configuration;

namespace PersonalExecutive.UnitTests.Configuration;

public sealed class DatabaseOptionsTests
{
    private static DatabaseOptions Resolve(Dictionary<string, string?> values)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build();

        var services = new ServiceCollection();
        services.AddDatabaseOptions(configuration);

        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IOptions<DatabaseOptions>>().Value;
    }

    [Fact]
    public void Missing_connection_string_fails_validation_and_names_the_key()
    {
        var exception = Assert.Throws<OptionsValidationException>(() => Resolve([]));

        Assert.Contains(DatabaseOptions.ConnectionStringKey, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Empty_connection_string_fails_validation_and_names_the_key()
    {
        var exception = Assert.Throws<OptionsValidationException>(
            () => Resolve(new() { ["ConnectionStrings:Default"] = "   " }));

        Assert.Contains(DatabaseOptions.ConnectionStringKey, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Migrate_on_startup_defaults_to_false()
    {
        var options = Resolve(new() { ["ConnectionStrings:Default"] = "Host=127.0.0.1;Database=test" });

        Assert.False(options.MigrateOnStartup);
    }

    [Fact]
    public void Configured_values_are_bound()
    {
        var options = Resolve(new()
        {
            ["ConnectionStrings:Default"] = "Host=127.0.0.1;Database=test",
            ["Database:MigrateOnStartup"] = "true",
        });

        Assert.Equal("Host=127.0.0.1;Database=test", options.ConnectionString);
        Assert.True(options.MigrateOnStartup);
    }
}
