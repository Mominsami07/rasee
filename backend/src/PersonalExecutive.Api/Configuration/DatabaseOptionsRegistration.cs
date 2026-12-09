using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace PersonalExecutive.Api.Configuration;

public static class DatabaseOptionsRegistration
{
    /// <summary>
    /// Binds and validates <see cref="DatabaseOptions"/>. Validation runs at startup
    /// (<see cref="OptionsBuilder{TOptions}.ValidateOnStart{TOptions}"/>), so a missing or empty
    /// connection string aborts the host with an error naming <c>ConnectionStrings:Default</c>.
    /// </summary>
    public static IServiceCollection AddDatabaseOptions(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<DatabaseOptions>()
            .Configure(options =>
            {
                options.ConnectionString = configuration.GetConnectionString("Default") ?? string.Empty;
                options.MigrateOnStartup = configuration.GetValue<bool>(DatabaseOptions.MigrateOnStartupKey);
            })
            .ValidateDataAnnotations()
            .ValidateOnStart();

        return services;
    }
}
