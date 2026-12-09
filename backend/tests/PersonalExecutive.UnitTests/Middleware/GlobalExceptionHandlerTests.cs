using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using PersonalExecutive.Api.Middleware;
using PersonalExecutive.Application.Common;
using PersonalExecutive.UnitTests.TestDoubles;

namespace PersonalExecutive.UnitTests.Middleware;

public sealed class GlobalExceptionHandlerTests
{
    private static DefaultHttpContext CreateContext()
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddProblemDetails()
            .BuildServiceProvider();

        return new DefaultHttpContext
        {
            RequestServices = services,
        }.WithRequest("POST", "/api/example").WithResponseBody();
    }

    [Fact]
    public async Task Validation_exception_maps_to_400_with_all_field_errors()
    {
        var handler = new GlobalExceptionHandler(new TestLogger<GlobalExceptionHandler>());
        var context = CreateContext();
        var errors = new Dictionary<string, string[]>
        {
            ["Title"] = ["Title is required.", "Title must be at most 200 characters."],
            ["DueDate"] = ["Due date must be in the future."],
        };

        var handled = await handler.TryHandleAsync(context, new ValidationException(errors), CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        Assert.StartsWith("application/problem+json", context.Response.ContentType, StringComparison.Ordinal);

        using var document = await ReadJsonAsync(context);
        var root = document.RootElement;
        Assert.Equal(400, root.GetProperty("status").GetInt32());
        var errorsElement = root.GetProperty("errors");
        Assert.Equal(2, errorsElement.GetProperty("Title").GetArrayLength());
        Assert.Equal("Title is required.", errorsElement.GetProperty("Title")[0].GetString());
        Assert.Equal("Due date must be in the future.", errorsElement.GetProperty("DueDate")[0].GetString());
    }

    [Fact]
    public async Task Unexpected_exception_maps_to_500_without_exception_details()
    {
        var logger = new TestLogger<GlobalExceptionHandler>();
        var handler = new GlobalExceptionHandler(logger);
        var context = CreateContext();
        const string secret = "Host=127.0.0.1;Password=super-secret";

        var handled = await handler.TryHandleAsync(context, new InvalidOperationException(secret), CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        Assert.StartsWith("application/problem+json", context.Response.ContentType, StringComparison.Ordinal);

        using var document = await ReadJsonAsync(context);
        var root = document.RootElement;
        Assert.Equal(500, root.GetProperty("status").GetInt32());
        Assert.DoesNotContain(secret, root.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidOperationException", root.GetRawText(), StringComparison.Ordinal);

        // The full exception is still logged server side.
        var logged = Assert.Single(logger.Entries);
        Assert.Equal(Microsoft.Extensions.Logging.LogLevel.Error, logged.Level);
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpContext context)
    {
        context.Response.Body.Position = 0;
        return await JsonDocument.ParseAsync(context.Response.Body);
    }
}

internal static class HttpContextTestExtensions
{
    public static DefaultHttpContext WithRequest(this DefaultHttpContext context, string method, string path)
    {
        context.Request.Method = method;
        context.Request.Path = path;
        return context;
    }

    public static DefaultHttpContext WithResponseBody(this DefaultHttpContext context)
    {
        context.Response.Body = new MemoryStream();
        return context;
    }
}
