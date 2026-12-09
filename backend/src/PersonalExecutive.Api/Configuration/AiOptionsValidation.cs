using System.ComponentModel.DataAnnotations;
using PersonalExecutive.Application.Assistant;

namespace PersonalExecutive.Api.Configuration;

/// <summary>
/// Startup validation of <c>Ai:*</c> (bound in <see cref="AiOptionsRegistration"/>). An invalid
/// model or base URL fails startup; a missing API key does not, the assistant is just "not
/// configured" (D-008).
/// </summary>
public static class AiOptionsValidation
{
    public static readonly IReadOnlyList<string> ReasoningEfforts = ["low", "high", "max"];

    public static ValidationResult? ValidateModel(string? model)
    {
        if (string.IsNullOrWhiteSpace(model) || !model.StartsWith(AiOptions.ModelPrefix, StringComparison.Ordinal))
        {
            return new ValidationResult(
                $"Configuration 'Ai:Model' must start with '{AiOptions.ModelPrefix}' (for example '{AiOptions.DefaultModel}').");
        }

        return ValidationResult.Success;
    }

    /// <summary>Absolute URL; https, or http only for a loopback capture server.</summary>
    public static ValidationResult? ValidateBaseUrl(string? baseUrl)
    {
        if (string.IsNullOrWhiteSpace(baseUrl)
            || !Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            return new ValidationResult("Configuration 'Ai:BaseUrl' must be an absolute http(s) URL.");
        }

        if (uri.Scheme == Uri.UriSchemeHttp && !IsLoopback(uri.Host))
        {
            return new ValidationResult(
                "Configuration 'Ai:BaseUrl' must use https (http is allowed only for 127.0.0.1 or localhost).");
        }

        return ValidationResult.Success;
    }

    public static ValidationResult? ValidateReasoningEffort(string? reasoningEffort) =>
        !string.IsNullOrWhiteSpace(reasoningEffort)
        && ReasoningEfforts.Contains(reasoningEffort.Trim(), StringComparer.OrdinalIgnoreCase)
            ? ValidationResult.Success
            : new ValidationResult("Configuration 'Ai:ReasoningEffort' must be one of: low, high, max.");

    public static ValidationResult? ValidateRange(string key, int value, int minimum, int maximum) =>
        value >= minimum && value <= maximum
            ? ValidationResult.Success
            : new ValidationResult($"Configuration '{key}' must be between {minimum} and {maximum}.");

    private static bool IsLoopback(string host) =>
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
        || string.Equals(host, "127.0.0.1", StringComparison.Ordinal)
        || string.Equals(host, "::1", StringComparison.Ordinal);
}
