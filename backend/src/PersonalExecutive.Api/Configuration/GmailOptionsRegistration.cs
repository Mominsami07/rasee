using Microsoft.Extensions.Options;
using PersonalExecutive.Application.Gmail;

namespace PersonalExecutive.Api.Configuration;

/// <summary>
/// Binds and validates <c>Gmail:*</c> at startup. <c>Gmail:AiMaxChars</c> (default 12000) must be
/// between 1000 and 50000: it caps how much email text one AI request may carry, so a nonsense value
/// (0, or a huge one) aborts the host with an error naming the key instead of silently sending
/// everything or nothing.
/// </summary>
public static class GmailOptionsRegistration
{
    public static IServiceCollection AddGmailOptions(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<GmailAiOptions>()
            .Bind(configuration.GetSection(GmailAiOptions.SectionName))
            .Validate(
                options => options.AiMaxChars >= GmailAiOptions.MinAiMaxChars && options.AiMaxChars <= GmailAiOptions.MaxAiMaxChars,
                $"Configuration 'Gmail:AiMaxChars' must be between {GmailAiOptions.MinAiMaxChars} and {GmailAiOptions.MaxAiMaxChars}.")
            .ValidateOnStart();

        // The email AI services take the resolved values directly.
        services.AddSingleton(serviceProvider => serviceProvider.GetRequiredService<IOptions<GmailAiOptions>>().Value);

        return services;
    }
}
