using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PersonalExecutive.Infrastructure.Google;

namespace PersonalExecutive.IntegrationTests.Infrastructure;

/// <summary>
/// A <see cref="WebApplicationFactory{TEntryPoint}"/> with an explicit, non-secret connection
/// string. The default points at an unreachable loopback port so readiness fails fast and no test
/// silently depends on a database. <see cref="AiProvider"/> replaces the SubQ provider in the host;
/// tests never call the network.
/// <para>
/// <b>Isolation from the machine:</b> the host runs in the <see cref="TestingEnvironment"/>
/// environment (never Development), so <c>appsettings.Development.json</c> and the developer's
/// <c>dotnet user-secrets</c> are not loaded. Everything a test needs is given in memory:
/// <c>Swagger:Enabled</c> replaces the Development-only Swagger, <c>Database:MigrateOnStartup</c> is
/// explicit, and the Data Protection key ring is always a per-factory temp directory.
/// </para>
/// </summary>
public sealed class ApiFactory(string connectionString, bool migrateOnStartup = false, string environment = ApiFactory.TestingEnvironment)
    : WebApplicationFactory<Program>
{
    /// <summary>The dedicated test environment: no Development config, no user-secrets.</summary>
    public const string TestingEnvironment = "Testing";

    public const string UnreachableConnectionString =
        "Host=127.0.0.1;Port=1;Database=personal_executive_test;Username=test;Password=test;Timeout=1;Command Timeout=1;Pooling=false";

    public CollectingLoggerProvider Logs { get; } = new();

    /// <summary>When set, the host uses this provider instead of <c>SubqAiProvider</c>.</summary>
    public FakeAiProvider? AiProvider { get; init; }

    /// <summary>
    /// When set, the Google token client's primary handler (so the token/revoke endpoints answer
    /// from the test, never from the network). Google is then configured with a fake client id.
    /// </summary>
    public HttpMessageHandler? GoogleTokenHandler { get; init; }

    /// <summary>
    /// When set, the Gmail typed client's primary handler (the Gmail endpoints answer from the test,
    /// never from the network).
    /// </summary>
    public HttpMessageHandler? GmailHandler { get; init; }

    /// <summary>
    /// When set, the Calendar typed client's primary handler (the Calendar endpoints answer from the
    /// test, never from the network).
    /// </summary>
    public HttpMessageHandler? CalendarHandler { get; init; }

    /// <summary>Extra <c>Google:*</c> settings (the key ring is always a temp directory in tests).</summary>
    public IReadOnlyDictionary<string, string?> GoogleSettings { get; init; } = new Dictionary<string, string?>();

    /// <summary>
    /// The Data Protection key ring of this factory's host: a fresh temp directory, deleted when
    /// the factory is disposed. Never the machine's real ring.
    /// </summary>
    public string KeyRingPath { get; } = Path.Combine(Path.GetTempPath(), "personal-executive-tests", Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.UseEnvironment(environment);
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            var settings = new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = connectionString,
                ["Database:MigrateOnStartup"] = migrateOnStartup ? "true" : "false",
                // What Development used to give the tests, now explicit.
                ["Swagger:Enabled"] = "true",
                // Keys in a per-run temp directory: never the repository, never the machine's ring.
                ["Google:KeyRingPath"] = KeyRingPath,
            };

            if (GoogleTokenHandler is not null)
            {
                settings["Google:ClientId"] = "test-client-id.apps.googleusercontent.com";
                settings["Google:ClientSecret"] = "test-client-secret";
                settings["Google:TokenEndpoint"] = "https://oauth2.googleapis.com/token";
                settings["Google:RevokeEndpoint"] = "https://oauth2.googleapis.com/revoke";
            }

            // The live Gmail client must never reach the real Gmail from a test.
            if (GmailHandler is not null)
            {
                settings["Google:GmailBaseUrl"] = "https://gmail.example.test/gmail/v1/users/me";
            }

            // The live Calendar client must never reach the real Calendar from a test.
            if (CalendarHandler is not null)
            {
                settings["Google:CalendarBaseUrl"] = "https://calendar.example.test/calendar/v3";
            }

            foreach (var (key, value) in GoogleSettings)
            {
                settings[key] = value;
            }

            configuration.AddInMemoryCollection(settings);
        });
        builder.ConfigureLogging(logging => logging.AddProvider(Logs));

        if (GoogleTokenHandler is not null)
        {
            builder.ConfigureTestServices(services =>
                services.AddHttpClient(GoogleTokenClient.HttpClientName)
                    .ConfigurePrimaryHttpMessageHandler(() => GoogleTokenHandler));
        }

        if (GmailHandler is not null)
        {
            builder.ConfigureTestServices(services =>
                services.AddHttpClient(PersonalExecutive.Infrastructure.Gmail.GmailClient.HttpClientName)
                    .ConfigurePrimaryHttpMessageHandler(() => GmailHandler));
        }

        if (CalendarHandler is not null)
        {
            builder.ConfigureTestServices(services =>
                services.AddHttpClient(PersonalExecutive.Infrastructure.Calendar.CalendarClient.HttpClientName)
                    .ConfigurePrimaryHttpMessageHandler(() => CalendarHandler));
        }

        if (AiProvider is not null)
        {
            // Replaces the scoped IAiProvider registration (SubqAiProvider) in the test host.
            builder.ConfigureTestServices(services =>
                services.AddScoped<PersonalExecutive.Application.Assistant.IAiProvider>(_ => AiProvider));
        }
    }

    public static JsonDocument ParseJson(string content) => JsonDocument.Parse(content);

    /// <summary>Deletes this factory's temp key ring (the host is disposed first).</summary>
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
        {
            DeleteKeyRing();
        }
    }

    /// <summary>
    /// Deletes this factory's temp key ring after an async disposal too (tests use
    /// <c>await using</c>, which does not necessarily go through <see cref="Dispose(bool)"/>).
    /// </summary>
    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        DeleteKeyRing();
    }

    /// <summary>Removes the temp key ring; an already deleted folder is not an error.</summary>
    private void DeleteKeyRing()
    {
        try
        {
            if (Directory.Exists(KeyRingPath))
            {
                Directory.Delete(KeyRingPath, recursive: true);
            }
        }
        catch (IOException)
        {
            // A leftover temp directory is harmless: it is outside the machine's real ring.
        }
        catch (UnauthorizedAccessException)
        {
            // Same: a locked key file must not fail the test run.
        }
    }
}
