using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace PersonalExecutive.Api.Health;

/// <summary>
/// Writes the JSON health response documented in <c>docs/ARCHITECTURE.md</c>:
/// <c>{ status, service, timestampUtc, checks: [{ name, status, durationMs, description }] }</c>.
/// </summary>
public static class HealthCheckResponseWriter
{
    public const string ServiceName = "PersonalExecutive.Api";

    /// <summary>
    /// Both health endpoints answer only GET and HEAD; other methods get 405 (as problem details
    /// through <c>UseStatusCodePages</c>).
    /// </summary>
    public static readonly IHttpMethodMetadata AllowedMethods = new HttpMethodMetadata(["GET", "HEAD"]);

    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public static async Task WriteAsync(HttpContext context, HealthReport report)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(report);

        var response = new HealthResponse(
            Status: report.Status.ToString(),
            Service: ServiceName,
            TimestampUtc: DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
            Checks: report.Entries
                .Select(entry => new HealthCheckEntryResponse(
                    Name: entry.Key,
                    Status: entry.Value.Status.ToString(),
                    DurationMs: Math.Round(entry.Value.Duration.TotalMilliseconds, 1),
                    Description: entry.Value.Description))
                .ToArray());

        context.Response.StatusCode = ToStatusCode(report.Status);
        context.Response.ContentType = "application/json; charset=utf-8";

        await JsonSerializer.SerializeAsync(context.Response.Body, response, SerializerOptions, context.RequestAborted);
    }

    /// <summary>200 for Healthy and Degraded (documented), 503 for Unhealthy.</summary>
    public static int ToStatusCode(HealthStatus status) =>
        status == HealthStatus.Unhealthy ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status200OK;

    private sealed record HealthResponse(string Status, string Service, string TimestampUtc, IReadOnlyList<HealthCheckEntryResponse> Checks);

    private sealed record HealthCheckEntryResponse(string Name, string Status, double DurationMs, string? Description);
}
