using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;
using Microsoft.Extensions.Options;
using PersonalExecutive.Application.Google;
using PersonalExecutive.Infrastructure.Google;

namespace PersonalExecutive.Api.Modules.Google;

/// <summary>
/// Registers the shared Google connection layer (D-009): the token client as a typed
/// <see cref="HttpClient"/>, Data Protection with its key ring outside the repository, the token
/// protector, the refresh coordinator (a singleton holding only a semaphore) and the connection and
/// token services.
/// </summary>
public static class GoogleRegistration
{
    /// <summary>%LOCALAPPDATA%/PersonalExecutive/keys, or the user profile when LOCALAPPDATA is unset.</summary>
    public static string DefaultKeyRingPath()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(root))
        {
            root = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        return Path.Combine(root, "PersonalExecutive", "keys");
    }

    public static IServiceCollection AddGoogleModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        // Keys outside the repository so a key is never committed with the code. The path is
        // resolved lazily from the FINAL configuration: WebApplicationFactory applies its
        // ConfigureAppConfiguration after Program.cs has run, so reading it here would see the
        // empty default and write into the machine's real key ring during tests.
        services.AddDataProtection().SetApplicationName("PersonalExecutive");
        services.AddOptions<KeyManagementOptions>()
            .Configure<IConfiguration, ILoggerFactory>((keyManagement, currentConfiguration, loggerFactory) =>
            {
                var configuredPath = currentConfiguration[$"{GoogleOptions.SectionName}:{nameof(GoogleOptions.KeyRingPath)}"];
                var keyRingPath = string.IsNullOrWhiteSpace(configuredPath)
                    ? DefaultKeyRingPath()
                    : Environment.ExpandEnvironmentVariables(configuredPath);

                keyManagement.XmlRepository = new FileSystemXmlRepository(new DirectoryInfo(keyRingPath), loggerFactory);

                if (OperatingSystem.IsWindows())
                {
                    // The keys are the only thing that can decrypt the stored Google tokens:
                    // encrypt them at rest with the machine/user DPAPI (shared framework, no package).
                    keyManagement.XmlEncryptor = new DpapiXmlEncryptor(protectToLocalMachine: false, loggerFactory);
                }
            });

        services.AddSingleton<ITokenProtector, DataProtectionTokenProtector>();

        services.AddHttpClient(GoogleTokenClient.HttpClientName);
        services.AddScoped<IGoogleTokenClient>(serviceProvider => new GoogleTokenClient(
            serviceProvider.GetRequiredService<IHttpClientFactory>().CreateClient(GoogleTokenClient.HttpClientName),
            serviceProvider.GetRequiredService<GoogleOptions>(),
            serviceProvider.GetRequiredService<ILogger<GoogleTokenClient>>()));

        // Singleton on purpose: it holds only a semaphore, never a scoped service (the container
        // test with strict scope validation guards that).
        services.AddSingleton<GoogleTokenRefreshCoordinator>();

        services.AddScoped<IGoogleConnectionService, GoogleConnectionService>();
        services.AddScoped<IGoogleTokenService, GoogleTokenService>();

        return services;
    }
}
