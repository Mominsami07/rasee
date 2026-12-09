using System.ComponentModel.DataAnnotations;
using PersonalExecutive.Application.Google;

namespace PersonalExecutive.Api.Configuration;

/// <summary>
/// Startup validation of <c>Google:*</c> (bound in <see cref="GoogleOptionsRegistration"/>).
/// A missing client id does <b>not</b> fail: the app runs in fake mode (D-009). The redirect must be a
/// loopback http URL handled by this API, and the endpoints must be absolute https (http only for a
/// loopback fake Google server the lead runs).
/// </summary>
public static class GoogleOptionsValidation
{
    public static ValidationResult? ValidateClientId(string? clientId) =>
        string.IsNullOrWhiteSpace(clientId) || !clientId.Any(char.IsControl)
            ? ValidationResult.Success
            : new ValidationResult("Configuration 'Google:ClientId' must not contain control characters.");

    /// <summary>An absolute http(s) URL on 127.0.0.1 or localhost (the loopback redirect).</summary>
    public static ValidationResult? ValidateRedirectUri(string? redirectUri)
    {
        if (!TryParseAbsolute(redirectUri, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return new ValidationResult("Configuration 'Google:RedirectUri' must be an absolute http(s) URL.");
        }

        return IsLoopback(uri.Host)
            ? ValidationResult.Success
            : new ValidationResult("Configuration 'Google:RedirectUri' must point at 127.0.0.1 or localhost.");
    }

    /// <summary>An absolute https URL; http only for a loopback host (a local fake Google server).</summary>
    public static ValidationResult? ValidateEndpoint(string key, string? endpoint)
    {
        if (!TryParseAbsolute(endpoint, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            return new ValidationResult($"Configuration '{key}' must be an absolute http(s) URL.");
        }

        if (uri.Scheme == Uri.UriSchemeHttp && !IsLoopback(uri.Host))
        {
            return new ValidationResult($"Configuration '{key}' must use https (http is allowed only for 127.0.0.1 or localhost).");
        }

        return ValidationResult.Success;
    }

    /// <summary>The frontend base URL (where the callback redirects the browser).</summary>
    public static ValidationResult? ValidateFrontendBaseUrl(string? frontendBaseUrl) =>
        TryParseAbsolute(frontendBaseUrl, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? ValidationResult.Success
            : new ValidationResult("Configuration 'Google:FrontendBaseUrl' must be an absolute http(s) URL.");

    /// <summary>
    /// The key ring must exist outside the repository (D-009): a path inside the working directory
    /// would commit keys with the code.
    /// </summary>
    public static ValidationResult? ValidateKeyRingPath(string? keyRingPath)
    {
        if (string.IsNullOrWhiteSpace(keyRingPath))
        {
            return ValidationResult.Success;
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(keyRingPath));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return new ValidationResult("Configuration 'Google:KeyRingPath' is not a valid path.");
        }

        var repositoryRoot = Path.GetFullPath(Directory.GetCurrentDirectory());
        return IsInside(fullPath, repositoryRoot)
            ? new ValidationResult("Configuration 'Google:KeyRingPath' must be outside the repository (never commit keys).")
            : ValidationResult.Success;
    }

    private static bool IsInside(string path, string directory)
    {
        var relative = Path.GetRelativePath(directory, path);
        return !Path.IsPathRooted(relative)
               && relative != ".."
               && !relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal);
    }

    private static bool TryParseAbsolute(string? value, out Uri uri)
    {
        uri = null!;
        return !string.IsNullOrWhiteSpace(value)
               && Uri.TryCreate(value, UriKind.Absolute, out var parsed)
               && (uri = parsed) is not null;
    }

    public static bool IsLoopback(string host) =>
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
        || string.Equals(host, "127.0.0.1", StringComparison.Ordinal)
        || string.Equals(host, "::1", StringComparison.Ordinal);
}
