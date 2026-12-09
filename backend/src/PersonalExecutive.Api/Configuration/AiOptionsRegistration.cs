using Microsoft.Extensions.Options;
using PersonalExecutive.Application.Assistant;
using ValidationResult = System.ComponentModel.DataAnnotations.ValidationResult;

namespace PersonalExecutive.Api.Configuration;

/// <summary>
/// Binds and validates <c>Ai:*</c> at startup. The API key is optional (the assistant then reports
/// itself as not configured), but the model prefix, the base URL, the reasoning effort and the
/// numeric ranges must be valid or the host aborts with an error naming the key.
/// </summary>
public static class AiOptionsRegistration
{
    public static IServiceCollection AddAiOptions(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<AiOptions>()
            .Bind(configuration.GetSection(AiOptions.SectionName))
            .Validate(
                options => AiOptionsValidation.ValidateModel(options.Model) == ValidationResult.Success,
                $"Configuration 'Ai:Model' must start with '{AiOptions.ModelPrefix}'.")
            .Validate(
                options => AiOptionsValidation.ValidateBaseUrl(options.BaseUrl) == ValidationResult.Success,
                "Configuration 'Ai:BaseUrl' must be an absolute https URL (http only for 127.0.0.1 or localhost).")
            .Validate(
                options => AiOptionsValidation.ValidateReasoningEffort(options.ReasoningEffort) == ValidationResult.Success,
                "Configuration 'Ai:ReasoningEffort' must be one of: low, high, max.")
            .Validate(
                options => AiOptionsValidation.ValidateRange("Ai:MaxTokens", options.MaxTokens, 1, 100_000) == ValidationResult.Success,
                "Configuration 'Ai:MaxTokens' must be between 1 and 100000.")
            .Validate(
                options => AiOptionsValidation.ValidateRange("Ai:RequestTimeoutSeconds", options.RequestTimeoutSeconds, 1, 600) == ValidationResult.Success,
                "Configuration 'Ai:RequestTimeoutSeconds' must be between 1 and 600.")
            .Validate(
                options => AiOptionsValidation.ValidateRange("Ai:MaxRetries", options.MaxRetries, 0, 10) == ValidationResult.Success,
                "Configuration 'Ai:MaxRetries' must be between 0 and 10.")
            .Validate(
                options => AiOptionsValidation.ValidateRange("Ai:MaxToolRounds", options.MaxToolRounds, 1, 20) == ValidationResult.Success,
                "Configuration 'Ai:MaxToolRounds' must be between 1 and 20.")
            .Validate(
                options => AiOptionsValidation.ValidateRange("Ai:MaxHistoryMessages", options.MaxHistoryMessages, 1, 500) == ValidationResult.Success,
                "Configuration 'Ai:MaxHistoryMessages' must be between 1 and 500.")
            .ValidateOnStart();

        // The provider and the context builder take the resolved values directly.
        services.AddSingleton(serviceProvider => serviceProvider.GetRequiredService<IOptions<AiOptions>>().Value);

        return services;
    }
}
