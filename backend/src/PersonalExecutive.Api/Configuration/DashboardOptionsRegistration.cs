using Microsoft.Extensions.Options;
using PersonalExecutive.Application.Dashboard;

namespace PersonalExecutive.Api.Configuration;

/// <summary>
/// Binds and validates <c>Dashboard:*</c> at startup (D-014): the working hours must be HH:mm
/// times with the end after the start, and <c>App:TimeZone</c> and <c>Calendar:TimeZone</c> must
/// resolve to the same zone (daily planning uses one zone for today, overdue, the calendar day
/// and the free slots). A bad value aborts the host with an error naming the key.
/// </summary>
public static class DashboardOptionsRegistration
{
    public static IServiceCollection AddDashboardOptions(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<DashboardOptions>()
            .Bind(configuration.GetSection(DashboardOptions.SectionName))
            .Validate(
                options => DashboardOptionsValidation.ValidateWorkday(options.WorkdayStart, options.WorkdayEnd)
                    == System.ComponentModel.DataAnnotations.ValidationResult.Success,
                $"Configuration '{DashboardOptions.WorkdayStartKey}' and '{DashboardOptions.WorkdayEndKey}' must be HH:mm times with the end after the start (for example 09:00 and 17:00).")
            .ValidateOnStart();

        // The one-zone rule: both keys are read from the final configuration.
        services.AddOptions<TimeZoneConsistencyOptions>()
            .Configure(options =>
            {
                options.AppTimeZoneId = configuration[AppOptions.TimeZoneKey];
                options.CalendarTimeZoneId = configuration["Calendar:TimeZone"];
            })
            .Validate(
                options => TimeZoneConsistency.Validate(options.AppTimeZoneId, options.CalendarTimeZoneId)
                    == System.ComponentModel.DataAnnotations.ValidationResult.Success,
                "Configuration 'App:TimeZone' and 'Calendar:TimeZone' must resolve to the same time zone (or both be empty).")
            .ValidateOnStart();

        // The dashboard services take the resolved values directly.
        services.AddSingleton(serviceProvider => serviceProvider.GetRequiredService<IOptions<DashboardOptions>>().Value);

        return services;
    }
}

/// <summary>The two zone settings the one-zone startup check compares.</summary>
public sealed class TimeZoneConsistencyOptions
{
    public string? AppTimeZoneId { get; set; }

    public string? CalendarTimeZoneId { get; set; }
}
