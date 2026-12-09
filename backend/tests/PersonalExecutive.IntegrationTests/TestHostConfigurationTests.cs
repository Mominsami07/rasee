using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using PersonalExecutive.Api.Modules.Google;
using PersonalExecutive.IntegrationTests.Infrastructure;

namespace PersonalExecutive.IntegrationTests;

/// <summary>
/// Guards that the test host never loads the machine's configuration: a developer's
/// <c>dotnet user-secrets</c> (a JSON source under %APPDATA%/Microsoft/UserSecrets) must not be a
/// configuration provider of the host, so no real client id (or secret) can ever reach a test.
/// <para>
/// The assertion message lists provider <b>types and names only</b>, never a configuration value.
/// </para>
/// </summary>
public sealed class TestHostConfigurationTests
{
    [Fact]
    public void The_test_host_loads_no_user_secrets_configuration()
    {
        using var factory = new ApiFactory(ApiFactory.UnreachableConnectionString);
        using var client = factory.CreateClient();

        var configuration = factory.Services.GetRequiredService<IConfiguration>();
        var sources = ((IConfigurationRoot)configuration).Providers
            .OfType<IConfigurationProvider>()
            .Select(Describe)
            .ToArray();

        var userSecrets = sources.Where(source => source.Contains("UserSecrets", StringComparison.OrdinalIgnoreCase)).ToArray();
        Assert.True(userSecrets.Length == 0, $"User-secrets sources found: {string.Join(", ", userSecrets)}");

        // No JSON file from the user-secrets folder either (it is loaded as a JsonConfigurationSource).
        var jsonFiles = ((IConfigurationRoot)configuration).Providers
            .OfType<JsonConfigurationProvider>()
            .Select(provider => provider.Source)
            .OfType<JsonConfigurationSource>()
            .Select(source => source.Path)
            .Where(path => path is not null && path.Contains("UserSecrets", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        Assert.True(jsonFiles.Length == 0, $"User-secrets JSON files found: {string.Join(", ", jsonFiles)}");

        // The environment is the dedicated test one, never Development (which loads user-secrets).
        var environment = factory.Services.GetRequiredService<IHostEnvironment>();
        Assert.Equal(ApiFactory.TestingEnvironment, environment.EnvironmentName);
    }

    /// <summary>
    /// The key ring of the real host is the factory's temp directory, never the machine's ring, and
    /// protecting a value writes the key there. This is the regression guard for the registration
    /// reading <c>Google:KeyRingPath</c> before the test configuration was applied: the path must be
    /// resolved lazily from the final configuration.
    /// </summary>
    [Fact]
    public async Task The_test_host_writes_data_protection_keys_to_its_temp_key_ring()
    {
        await using var factory = new ApiFactory(ApiFactory.UnreachableConnectionString);
        using var client = factory.CreateClient();

        var keyManagement = factory.Services.GetRequiredService<IOptions<KeyManagementOptions>>().Value;
        var repository = Assert.IsType<FileSystemXmlRepository>(keyManagement.XmlRepository);
        Assert.Equal(factory.KeyRingPath, repository.Directory.FullName);

        var defaultRing = new DirectoryInfo(GoogleRegistration.DefaultKeyRingPath()).FullName;
        Assert.False(
            repository.Directory.FullName.StartsWith(defaultRing, StringComparison.OrdinalIgnoreCase),
            "The test host must not use the machine's default key ring.");

        if (OperatingSystem.IsWindows())
        {
            Assert.IsType<DpapiXmlEncryptor>(keyManagement.XmlEncryptor);
        }

        var protector = factory.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("key-ring-guard");
        protector.Protect("synthetic-value");

        Assert.True(
            Directory.Exists(factory.KeyRingPath) && Directory.EnumerateFiles(factory.KeyRingPath, "key-*.xml").Any(),
            "Protecting a value must create a key file in the factory's temp key ring.");
    }

    /// <summary>Provider type and name only: never a value.</summary>
    private static string Describe(IConfigurationProvider provider) =>
        $"{provider.GetType().Name} ({provider} path={PathOf(provider) ?? "none"})";

    private static string? PathOf(IConfigurationProvider provider) =>
        provider is JsonConfigurationProvider { Source: JsonConfigurationSource source } ? source.Path : null;
}
