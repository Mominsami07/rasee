using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PersonalExecutive.Application.Google;

namespace PersonalExecutive.Infrastructure.Google;

/// <summary>
/// The Google token endpoint over a typed <see cref="HttpClient"/> (<c>docs/GOOGLE_API.md</c>):
/// form-urlencoded posts, JSON responses parsed for <c>access_token</c>, <c>expires_in</c>,
/// <c>refresh_token</c>, <c>scope</c> and <c>token_type</c>; errors as <c>{error, error_description}</c>
/// where only the <c>error</c> code is kept (<c>invalid_grant</c> means reconnect).
/// <para>
/// Logging: one line per call with the endpoint kind and the HTTP status. Tokens, the code, the
/// verifier, the client secret and response bodies are <b>never</b> logged.
/// </para>
/// </summary>
public sealed class GoogleTokenClient(
    HttpClient httpClient,
    GoogleOptions options,
    ILogger<GoogleTokenClient> logger) : IGoogleTokenClient
{
    public const string HttpClientName = "Google";

    public async Task<GoogleTokenResponse> ExchangeCodeAsync(
        string code,
        string codeVerifier,
        string redirectUri,
        CancellationToken cancellationToken)
    {
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = redirectUri,
            ["client_id"] = options.ClientId ?? string.Empty,
            ["code_verifier"] = codeVerifier,
        };

        // Desktop clients may skip the secret; when one is configured, Google expects it here.
        if (!string.IsNullOrWhiteSpace(options.ClientSecret))
        {
            form["client_secret"] = options.ClientSecret;
        }

        return await PostAsync("token exchange", options.TokenEndpoint, form, cancellationToken);
    }

    public async Task<GoogleTokenResponse> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
            ["client_id"] = options.ClientId ?? string.Empty,
        };

        if (!string.IsNullOrWhiteSpace(options.ClientSecret))
        {
            form["client_secret"] = options.ClientSecret;
        }

        return await PostAsync("token refresh", options.TokenEndpoint, form, cancellationToken);
    }

    public async Task<bool> RevokeAsync(string token, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, options.RevokeEndpoint)
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["token"] = token }),
            };

            using var response = await httpClient.SendAsync(request, cancellationToken);
            LogCall("revoke", response.StatusCode);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException)
        {
            logger.LogWarning("Google revoke call failed: the endpoint is unreachable.");
            return false;
        }
    }

    private async Task<GoogleTokenResponse> PostAsync(
        string operation,
        string endpoint,
        Dictionary<string, string> form,
        CancellationToken cancellationToken)
    {
        HttpResponseMessage? response = null;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = new FormUrlEncodedContent(form),
            };

            response = await httpClient.SendAsync(request, cancellationToken);
            LogCall(operation, response.StatusCode);

            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                // Only the short error code leaves this method (never the body or its description).
                throw GoogleTokenException.FromErrorCode(ReadErrorCode(body));
            }

            return ParseTokenResponse(body);
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning("Google token call failed: the endpoint is unreachable.");
            throw GoogleTokenException.Unavailable() is var unavailable
                ? new GoogleTokenException(unavailable.ErrorCode, unavailable.Message, exception)
                : unavailable;
        }
        finally
        {
            response?.Dispose();
        }
    }

    /// <summary>
    /// Reads the documented fields only. An unreadable body is a typed failure, never a 500 with
    /// parser text.
    /// </summary>
    public static GoogleTokenResponse ParseTokenResponse(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;

            var accessToken = root.TryGetProperty("access_token", out var accessElement) && accessElement.ValueKind == JsonValueKind.String
                ? accessElement.GetString()
                : null;
            if (string.IsNullOrEmpty(accessToken))
            {
                throw GoogleTokenException.FromErrorCode(ReadErrorCode(body));
            }

            return new GoogleTokenResponse(
                accessToken,
                GetString(root, "refresh_token"),
                GetString(root, "scope"),
                GetString(root, "token_type"),
                root.TryGetProperty("expires_in", out var expires) && expires.ValueKind == JsonValueKind.Number
                    && expires.TryGetInt32(out var seconds)
                        ? seconds
                        : 3600);
        }
        catch (JsonException)
        {
            throw GoogleTokenException.Unavailable();
        }
    }

    /// <summary>The OAuth error code (<c>invalid_grant</c>, ...), or null. Never the description.</summary>
    public static string? ReadErrorCode(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.TryGetProperty("error", out var error)
                   && error.ValueKind == JsonValueKind.String
                ? error.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? GetString(JsonElement root, string property) =>
        root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>Metadata only: the operation and the status, never the request or response content.</summary>
    private void LogCall(string operation, HttpStatusCode statusCode) =>
        logger.LogInformation(
            "Google {Operation} call: status {Status}.",
            operation,
            ((int)statusCode).ToString(CultureInfo.InvariantCulture));
}
