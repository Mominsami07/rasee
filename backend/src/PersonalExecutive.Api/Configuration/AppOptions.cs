using System.ComponentModel.DataAnnotations;
using System.Globalization;
using PersonalExecutive.Application.Assistant;

namespace PersonalExecutive.Api.Configuration;

/// <summary>
/// Application-level options. <see cref="TimeZoneId"/> is an IANA time zone id (for example
/// <c>Europe/Berlin</c>) used for "today" and "overdue"; it defaults to the machine's local zone.
/// </summary>
public sealed class AppOptions
{
    public const string SectionName = "App";

    public const string TimeZoneKey = "App:TimeZone";

    /// <summary>IANA time zone id; empty or null means the machine's local zone.</summary>
    public string? TimeZoneId { get; set; }

    /// <summary>Resolves the configured zone, falling back to the machine's local zone.</summary>
    public TimeZoneInfo ResolveTimeZone()
    {
        if (string.IsNullOrWhiteSpace(TimeZoneId))
        {
            return TimeZoneInfo.Local;
        }

        if (TimeZoneInfo.TryFindSystemTimeZoneById(TimeZoneId, out var timeZone))
        {
            return timeZone;
        }

        // Windows installations may not carry the IANA database but do have the mapping data.
        if (TimeZoneInfo.TryConvertIanaIdToWindowsId(TimeZoneId, out var windowsId)
            && TimeZoneInfo.TryFindSystemTimeZoneById(windowsId, out timeZone))
        {
            return timeZone;
        }

        throw new InvalidOperationException(
            $"Configuration '{TimeZoneKey}' is not a known time zone id ('{TimeZoneId}'). Use an IANA id such as 'Europe/Berlin'.");
    }

    /// <summary>Startup validation: the configured id must resolve to a time zone.</summary>
    public static ValidationResult? ValidateTimeZone(string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            return ValidationResult.Success;
        }

        var options = new AppOptions { TimeZoneId = timeZoneId };
        try
        {
            options.ResolveTimeZone();
            return ValidationResult.Success;
        }
        catch (InvalidOperationException exception)
        {
            return new ValidationResult(exception.Message);
        }
    }
}

/// <summary>Binds and validates <see cref="AppOptions"/> (validation runs at startup).</summary>
public static class AppOptionsRegistration
{
    public static IServiceCollection AddAppOptions(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<AppOptions>()
            .Configure(options => options.TimeZoneId = configuration[AppOptions.TimeZoneKey])
            .Validate(
                options => AppOptions.ValidateTimeZone(options.TimeZoneId) == ValidationResult.Success,
                string.Format(
                    CultureInfo.InvariantCulture,
                    "Configuration '{0}' must be a valid IANA time zone id (for example 'Europe/Berlin').",
                    AppOptions.TimeZoneKey))
            .ValidateOnStart();

        return services;
    }
}
