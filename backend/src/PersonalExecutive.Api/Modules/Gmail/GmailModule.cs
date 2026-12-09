using PersonalExecutive.Application.Gmail;
using PersonalExecutive.Application.Google;
using PersonalExecutive.Infrastructure.Gmail;

namespace PersonalExecutive.Api.Modules.Gmail;

/// <summary>
/// Registers the Gmail module (D-009). The client is chosen by configuration: without
/// <c>Google:ClientId</c> the app is in fake mode and uses <see cref="FakeGmailClient"/> (demo data,
/// no network); with it, the live <see cref="GmailClient"/> runs on a typed <see cref="HttpClient"/>
/// whose base address is <c>Google:GmailBaseUrl</c>.
/// </summary>
public static class GmailRegistration
{
    public static IServiceCollection AddGmailModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // One decision for the whole app, taken from the same options as the Google connection.
        // The live client must get the NAMED client: it carries the Gmail base address, while the
        // default client has none and every request would fail with an invalid request URI.
        services.AddScoped<IGmailClient>(serviceProvider =>
            serviceProvider.GetRequiredService<GoogleOptions>().IsConfigured
                ? new GmailClient(
                    serviceProvider.GetRequiredService<IHttpClientFactory>().CreateClient(GmailClient.HttpClientName),
                    serviceProvider.GetRequiredService<IGoogleTokenService>(),
                    serviceProvider.GetRequiredService<ILogger<GmailClient>>())
                : new FakeGmailClient());

        services.AddHttpClient(GmailClient.HttpClientName, (serviceProvider, client) =>
            client.BaseAddress = new Uri(
                serviceProvider.GetRequiredService<GoogleOptions>().GmailBaseUrl.TrimEnd('/') + "/",
                UriKind.Absolute));

        services.AddScoped<IGmailService, GmailService>();

        // The email AI (always without tools) and the approval-gated drafts (D-011).
        services.AddScoped<EmailAiService>();
        services.AddScoped<IEmailAiAppService, EmailAiAppService>();
        services.AddScoped<IActionItemService, ActionItemService>();
        services.AddScoped<IEmailDraftService, EmailDraftService>();

        return services;
    }

    /// <summary>Maps the <c>/api/gmail</c> route group (reads, email AI and drafts).</summary>
    public static IEndpointRouteBuilder MapGmailModule(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGmailEndpoints();
        return endpoints;
    }
}
