using Microsoft.AspNetCore.Diagnostics;
using PersonalExecutive.Application.Common;

namespace PersonalExecutive.Api.Middleware;

/// <summary>
/// Maps unhandled exceptions to RFC 7807 problem details.
/// Validation failures become 400 with every field error; anything else becomes a generic 500
/// (no exception message, stack trace or connection string is sent to the client) while the full
/// exception is logged server side.
/// </summary>
public sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        if (exception is ValidationException validationException)
        {
            logger.LogWarning(
                "Validation failed for {Method} {Path}. Invalid fields: {InvalidFields}",
                httpContext.Request.Method,
                httpContext.Request.Path,
                string.Join(", ", validationException.Errors.Keys));

            await Results.ValidationProblem(
                    validationException.Errors,
                    detail: "See the errors property for details.",
                    instance: httpContext.Request.Path,
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "One or more validation errors occurred.")
                .ExecuteAsync(httpContext)
                .ConfigureAwait(false);

            return true;
        }

        logger.LogError(
            exception,
            "Unhandled exception while processing {Method} {Path}.",
            httpContext.Request.Method,
            httpContext.Request.Path);

        await Results.Problem(
                detail: "The server encountered an unexpected error. Use the trace id to find it in the server logs.",
                instance: httpContext.Request.Path,
                statusCode: StatusCodes.Status500InternalServerError,
                title: "An unexpected error occurred.")
            .ExecuteAsync(httpContext)
            .ConfigureAwait(false);

        return true;
    }
}
