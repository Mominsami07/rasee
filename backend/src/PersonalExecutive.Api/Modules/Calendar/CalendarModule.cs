using Microsoft.Extensions.Options;
using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Google;
using PersonalExecutive.Infrastructure.Calendar;

namespace PersonalExecutive.Api.Modules.Calendar;

/// <summary>
/// Registers the Calendar module (D-012). The client is chosen by configuration exactly like the
/// Gmail client: without <c>Google:ClientId</c> the app is in fake mode and uses
/// <see cref="FakeCalendarClient"/> (demo data, no network); with it, the live
/// <see cref="CalendarClient"/> runs on a named <see cref="HttpClient"/> whose base address is
/// <c>Google:CalendarBaseUrl</c>.
/// </summary>
public static class CalendarModule
{
    public static IServiceCollection AddCalendarModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // One decision for the whole app, taken from the same options as the Google connection.
        // The live client must get the NAMED client: it carries the Calendar base address.
        services.AddScoped<ICalendarClient>(serviceProvider =>
            serviceProvider.GetRequiredService<GoogleOptions>().IsConfigured
                ? new CalendarClient(
                    serviceProvider.GetRequiredService<IHttpClientFactory>().CreateClient(CalendarClient.HttpClientName),
                    serviceProvider.GetRequiredService<IGoogleTokenService>(),
                    serviceProvider.GetRequiredService<ILogger<CalendarClient>>())
                : new FakeCalendarClient(
                    serviceProvider.GetRequiredService<CalendarOptions>(),
                    serviceProvider.GetRequiredService<TimeProvider>()));

        services.AddHttpClient(CalendarClient.HttpClientName, (serviceProvider, client) =>
            client.BaseAddress = new Uri(
                serviceProvider.GetRequiredService<GoogleOptions>().CalendarBaseUrl.TrimEnd('/') + "/",
                UriKind.Absolute));

        services.AddScoped<ICalendarService, CalendarService>();

        // The approval-gated proposals (D-012, the pattern of D-011).
        services.AddScoped<ICalendarProposalService, CalendarProposalService>();

        return services;
    }

    /// <summary>Maps the <c>/api/calendar</c> route group (reads and proposals).</summary>
    public static IEndpointRouteBuilder MapCalendarModule(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var group = endpoints.MapGroup("/api/calendar").WithTags("Calendar");
        group.MapCalendarReadEndpoints();
        group.MapCalendarProposalEndpoints();
        return endpoints;
    }

    /// <summary>Binds the resolved <see cref="CalendarOptions"/> for the services that take it directly.</summary>
    public static IServiceCollection AddCalendarOptionsSingleton(this IServiceCollection services) =>
        services.AddSingleton(serviceProvider => serviceProvider.GetRequiredService<IOptions<CalendarOptions>>().Value);
}
