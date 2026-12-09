using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;
using PersonalExecutive.Application.Calendar;

namespace PersonalExecutive.Api.Configuration;

/// <summary>
/// Binds and validates <c>Calendar:*</c> at startup. <c>Calendar:TimeZone</c> is an IANA id (empty =
/// the machine's local zone): an unknown id aborts the host with an error naming the key instead of
/// silently computing windows in the wrong zone.
/// </summary>
public static class CalendarOptionsRegistration
{
    public static IServiceCollection AddCalendarOptions(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<CalendarOptions>()
            .Bind(configuration.GetSection(CalendarOptions.SectionName))
            .Validate(
                options => CalendarOptionsValidation.ValidateTimeZone(options.TimeZoneId) == ValidationResult.Success,
                $"Configuration '{CalendarOptions.TimeZoneKey}' must be a valid IANA time zone id (for example 'Europe/Berlin').")
            .ValidateOnStart();

        // The calendar services take the resolved values directly.
        services.AddSingleton(serviceProvider => serviceProvider.GetRequiredService<IOptions<CalendarOptions>>().Value);

        return services;
    }
}

/// <summary>Startup validation of <c>Calendar:*</c>.</summary>
public static class CalendarOptionsValidation
{
    public static ValidationResult? ValidateTimeZone(string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            return ValidationResult.Success;
        }

        try
        {
            CalendarTimeZone.Resolve(timeZoneId);
            return ValidationResult.Success;
        }
        catch (InvalidOperationException exception)
        {
            return new ValidationResult(exception.Message);
        }
    }
}
