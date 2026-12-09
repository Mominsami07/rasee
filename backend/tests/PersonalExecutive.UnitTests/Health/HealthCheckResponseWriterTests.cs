using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using PersonalExecutive.Api.Health;

namespace PersonalExecutive.UnitTests.Health;

public sealed class HealthCheckResponseWriterTests
{
    private static async Task<(int StatusCode, string? ContentType, JsonDocument Body)> WriteAsync(HealthReport report)
    {
        var context = new DefaultHttpContext { Response = { Body = new MemoryStream() } };

        await HealthCheckResponseWriter.WriteAsync(context, report);

        context.Response.Body.Position = 0;
        var document = await JsonDocument.ParseAsync(context.Response.Body);
        return (context.Response.StatusCode, context.Response.ContentType, document);
    }

    [Fact]
    public async Task Healthy_report_returns_200_with_the_documented_shape()
    {
        var report = new HealthReport(
            new Dictionary<string, HealthReportEntry>
            {
                ["postgres"] = new(HealthStatus.Healthy, null, TimeSpan.FromMilliseconds(4.13), null, null),
            },
            TimeSpan.FromMilliseconds(4.13));

        var (statusCode, contentType, body) = await WriteAsync(report);
        using (body)
        {
            Assert.Equal(StatusCodes.Status200OK, statusCode);
            Assert.StartsWith("application/json", contentType, StringComparison.Ordinal);

            var root = body.RootElement;
            Assert.Equal("Healthy", root.GetProperty("status").GetString());
            Assert.Equal("PersonalExecutive.Api", root.GetProperty("service").GetString());
            Assert.True(DateTimeOffset.TryParse(root.GetProperty("timestampUtc").GetString(), out _));

            var check = Assert.Single(root.GetProperty("checks").EnumerateArray());
            Assert.Equal("postgres", check.GetProperty("name").GetString());
            Assert.Equal("Healthy", check.GetProperty("status").GetString());
            Assert.Equal(4.1, check.GetProperty("durationMs").GetDouble());
            Assert.Equal(JsonValueKind.Null, check.GetProperty("description").ValueKind);
        }
    }

    [Fact]
    public async Task Unhealthy_report_returns_503_with_the_description()
    {
        var report = new HealthReport(
            new Dictionary<string, HealthReportEntry>
            {
                ["postgres"] = new(HealthStatus.Unhealthy, "connection refused", TimeSpan.FromMilliseconds(12.5), null, null),
            },
            TimeSpan.FromMilliseconds(12.5));

        var (statusCode, _, body) = await WriteAsync(report);
        using (body)
        {
            Assert.Equal(StatusCodes.Status503ServiceUnavailable, statusCode);
            var root = body.RootElement;
            Assert.Equal("Unhealthy", root.GetProperty("status").GetString());
            var check = Assert.Single(root.GetProperty("checks").EnumerateArray());
            Assert.Equal("Unhealthy", check.GetProperty("status").GetString());
            Assert.Equal("connection refused", check.GetProperty("description").GetString());
        }
    }

    [Fact]
    public async Task Degraded_report_returns_200_as_documented()
    {
        var report = new HealthReport(
            new Dictionary<string, HealthReportEntry>
            {
                ["postgres"] = new(HealthStatus.Degraded, "slow", TimeSpan.FromMilliseconds(4000), null, null),
            },
            TimeSpan.FromMilliseconds(4000));

        var (statusCode, _, body) = await WriteAsync(report);
        using (body)
        {
            Assert.Equal(StatusCodes.Status200OK, statusCode);
            Assert.Equal("Degraded", body.RootElement.GetProperty("status").GetString());
        }
    }
}
