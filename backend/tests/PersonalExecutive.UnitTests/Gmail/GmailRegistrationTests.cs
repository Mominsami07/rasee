using System.Net;
using Microsoft.Extensions.DependencyInjection;
using PersonalExecutive.Api.Modules.Gmail;
using PersonalExecutive.Application.Gmail;
using PersonalExecutive.Application.Google;
using PersonalExecutive.Infrastructure.Gmail;

namespace PersonalExecutive.UnitTests.Gmail;

/// <summary>
/// The real <see cref="GmailRegistration.AddGmailModule"/> registration in live mode: the client
/// must run on the NAMED <c>Gmail</c> HttpClient, whose base address is <c>Google:GmailBaseUrl</c>.
/// <see cref="GmailClientTests"/> build the client with their own HttpClient, so only this test can
/// see a registration that hands out the default client (no base address, every call would fail).
/// </summary>
public sealed class GmailRegistrationTests
{
    [Fact]
    public async Task The_live_registration_uses_the_named_client_with_the_gmail_base_address()
    {
        var handler = new GmailStubHandler()
            .Route("/profile", HttpStatusCode.OK, """{"emailAddress":"demo.user@example.com"}""");

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(new GoogleOptions
        {
            ClientId = "test-client-id.apps.googleusercontent.com",
            GmailBaseUrl = "https://gmail.example.test/gmail/v1/users/me",
        });
        services.AddSingleton<IGoogleTokenService>(new ScriptedTokenService().Always("fixed-token"));
        services.AddGmailModule();
        services.AddHttpClient(GmailClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => handler);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var client = scope.ServiceProvider.GetRequiredService<IGmailClient>();

        var profile = await client.GetProfileAsync(CancellationToken.None);

        Assert.Equal("demo.user@example.com", profile.EmailAddress);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("https://gmail.example.test/gmail/v1/users/me/profile", request.Uri.AbsoluteUri);
        Assert.Equal("Bearer fixed-token", request.Authorization);
    }
}
