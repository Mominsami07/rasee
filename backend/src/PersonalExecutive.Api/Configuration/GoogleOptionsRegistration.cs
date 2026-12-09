using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;
using PersonalExecutive.Application.Google;

namespace PersonalExecutive.Api.Configuration;

/// <summary>
/// Binds and validates <c>Google:*</c> at startup. A missing <c>Google:ClientId</c> is allowed (fake
/// mode); a redirect that is not loopback, an endpoint that is not https (or loopback http), or a key
/// ring inside the repository aborts the host with an error naming the key.
/// </summary>
public static class GoogleOptionsRegistration
{
    public static IServiceCollection AddGoogleOptions(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<GoogleOptions>()
            .Bind(configuration.GetSection(GoogleOptions.SectionName))
            .Validate(
                options => GoogleOptionsValidation.ValidateClientId(options.ClientId) == ValidationResult.Success,
                "Configuration 'Google:ClientId' must not contain control characters.")
            .Validate(
                options => GoogleOptionsValidation.ValidateRedirectUri(options.RedirectUri) == ValidationResult.Success,
                "Configuration 'Google:RedirectUri' must be an absolute http URL on 127.0.0.1 or localhost.")
            .Validate(
                options => GoogleOptionsValidation.ValidateEndpoint("Google:AuthEndpoint", options.AuthEndpoint) == ValidationResult.Success,
                "Configuration 'Google:AuthEndpoint' must be an absolute https URL (http only for 127.0.0.1 or localhost).")
            .Validate(
                options => GoogleOptionsValidation.ValidateEndpoint("Google:TokenEndpoint", options.TokenEndpoint) == ValidationResult.Success,
                "Configuration 'Google:TokenEndpoint' must be an absolute https URL (http only for 127.0.0.1 or localhost).")
            .Validate(
                options => GoogleOptionsValidation.ValidateEndpoint("Google:RevokeEndpoint", options.RevokeEndpoint) == ValidationResult.Success,
                "Configuration 'Google:RevokeEndpoint' must be an absolute https URL (http only for 127.0.0.1 or localhost).")
            .Validate(
                options => GoogleOptionsValidation.ValidateEndpoint("Google:GmailBaseUrl", options.GmailBaseUrl) == ValidationResult.Success,
                "Configuration 'Google:GmailBaseUrl' must be an absolute https URL (http only for 127.0.0.1 or localhost).")
            .Validate(
                options => GoogleOptionsValidation.ValidateEndpoint("Google:CalendarBaseUrl", options.CalendarBaseUrl) == ValidationResult.Success,
                "Configuration 'Google:CalendarBaseUrl' must be an absolute https URL (http only for 127.0.0.1 or localhost).")
            .Validate(
                options => GoogleOptionsValidation.ValidateFrontendBaseUrl(options.FrontendBaseUrl) == ValidationResult.Success,
                "Configuration 'Google:FrontendBaseUrl' must be an absolute http(s) URL.")
            .Validate(
                options => GoogleOptionsValidation.ValidateKeyRingPath(options.KeyRingPath) == ValidationResult.Success,
                "Configuration 'Google:KeyRingPath' must be outside the repository.")
            .ValidateOnStart();

        // The connection and token services take the resolved values directly.
        services.AddSingleton(serviceProvider => serviceProvider.GetRequiredService<IOptions<GoogleOptions>>().Value);

        return services;
    }
}
