using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PersonalExecutive.Api.Modules.Google;

namespace PersonalExecutive.UnitTests.Google;

/// <summary>
/// The Data Protection registration of the Google module: the key ring is the configured
/// directory and, on Windows, encrypted at rest with DPAPI (the keys are the only thing that can
/// decrypt the stored Google tokens).
/// <para>
/// The key ring path is always an explicit temp directory here, deleted at the end of each test
/// (B-003): the machine's real ring is never read or written, and nothing is left in %TEMP%.
/// </para>
/// </summary>
public sealed class GoogleRegistrationTests
{
    [Fact]
    public void The_key_ring_is_the_configured_directory_and_is_dpapi_protected_on_windows()
    {
        var keyRingPath = Path.Combine(Path.GetTempPath(), "personal-executive-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Google:KeyRingPath"] = keyRingPath })
                .Build();

            var services = new ServiceCollection();
            services.AddLogging();
            // The registration resolves the path lazily from IConfiguration at options build time.
            services.AddSingleton<IConfiguration>(configuration);
            services.AddGoogleModule(configuration);

            using var provider = services.BuildServiceProvider();
            var keyManagement = provider.GetRequiredService<IOptions<KeyManagementOptions>>().Value;

            var repository = Assert.IsType<FileSystemXmlRepository>(keyManagement.XmlRepository);
            Assert.Equal(new DirectoryInfo(keyRingPath).FullName, repository.Directory.FullName);

            if (OperatingSystem.IsWindows())
            {
                Assert.IsType<DpapiXmlEncryptor>(keyManagement.XmlEncryptor);
            }
            else
            {
                // DPAPI is Windows only: the app logs a warning instead (Program.cs).
                Assert.Null(keyManagement.XmlEncryptor);
            }
        }
        finally
        {
            Delete(keyRingPath);
        }
    }

    [Fact]
    public void An_empty_key_ring_path_falls_back_to_the_default()
    {
        var configuration = new ConfigurationBuilder().Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddGoogleModule(configuration);

        using var provider = services.BuildServiceProvider();
        var keyManagement = provider.GetRequiredService<IOptions<KeyManagementOptions>>().Value;

        var repository = Assert.IsType<FileSystemXmlRepository>(keyManagement.XmlRepository);
        Assert.Equal(new DirectoryInfo(GoogleRegistration.DefaultKeyRingPath()).FullName, repository.Directory.FullName);

        // Nothing was written: the repository is only resolved, never used.
    }

    [Fact]
    public async Task The_temp_key_ring_is_deleted_when_its_owner_is_disposed()
    {
        // The same contract as ApiFactory (B-003): after a sync or an async disposal, no folder.
        string syncPath;
        using (var keyRing = new TempKeyRing())
        {
            syncPath = keyRing.Path;
            Directory.CreateDirectory(syncPath);
            Assert.True(Directory.Exists(syncPath));
        }

        Assert.False(Directory.Exists(syncPath));

        string asyncPath;
        await using (var keyRing = new TempKeyRing())
        {
            asyncPath = keyRing.Path;
            Directory.CreateDirectory(asyncPath);
            File.WriteAllText(Path.Combine(asyncPath, "key-1.xml"), "synthetic");
        }

        Assert.False(Directory.Exists(asyncPath));

        // A second deletion of an already deleted folder is not an error.
        var again = new TempKeyRing();
        again.Dispose();
        again.Dispose();
    }

    /// <summary>A temp key-ring directory (the same parent as ApiFactory's) deleted on dispose.</summary>
    private sealed class TempKeyRing : IDisposable, IAsyncDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "personal-executive-tests",
            Guid.NewGuid().ToString("N"));

        public void Dispose() => Delete();

        public ValueTask DisposeAsync()
        {
            Delete();
            return ValueTask.CompletedTask;
        }

        private void Delete() => GoogleRegistrationTests.Delete(Path);
    }

    /// <summary>Deletes a temp key-ring folder; an already deleted one is not an error.</summary>
    private static void Delete(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
