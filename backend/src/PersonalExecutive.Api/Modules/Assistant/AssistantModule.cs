using PersonalExecutive.Application.Assistant;

namespace PersonalExecutive.Api.Modules.Assistant;

/// <summary>Registration of the Assistant module (the <c>/api/assistant</c> route group).</summary>
public static class AssistantModule
{
    public static IEndpointRouteBuilder MapAssistantModule(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapAssistantEndpoints();
        return endpoints;
    }
}

/// <summary>
/// Maps an <see cref="AiProviderException"/> to a problem details result. The message is the safe,
/// user-readable one of the exception (never the key, the raw body or headers), so the client can
/// show it and the user can retry.
/// </summary>
public static class AiProviderProblemMapping
{
    /// <summary>
    /// 503 for NotConfigured, Unavailable, Timeout and RateLimited (the service, not the request, is
    /// the problem); 502 for InvalidKey, InsufficientCredits, ModelNotAllowed, BadRequest and
    /// ContextTooLong (the service rejected our request as configured or built).
    /// </summary>
    public static int ToStatusCode(AiProviderFailureKind kind) => kind switch
    {
        AiProviderFailureKind.NotConfigured
            or AiProviderFailureKind.Unavailable
            or AiProviderFailureKind.Timeout
            or AiProviderFailureKind.RateLimited => StatusCodes.Status503ServiceUnavailable,
        _ => StatusCodes.Status502BadGateway,
    };

    public static IResult ToProblem(AiProviderException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        return TypedResults.Problem(
            title: exception.Kind switch
            {
                AiProviderFailureKind.NotConfigured => "AI assistant is not configured.",
                AiProviderFailureKind.InvalidKey => "AI assistant rejected the API key.",
                AiProviderFailureKind.InsufficientCredits => "AI assistant has insufficient credits.",
                AiProviderFailureKind.ModelNotAllowed => "AI model is not allowed.",
                AiProviderFailureKind.RateLimited => "AI assistant is rate limited.",
                AiProviderFailureKind.Unavailable => "AI assistant is unavailable.",
                AiProviderFailureKind.Timeout => "AI assistant timed out.",
                AiProviderFailureKind.ContextTooLong => "Conversation is too long for the AI model.",
                _ => "AI request was rejected.",
            },
            detail: exception.Message,
            statusCode: ToStatusCode(exception.Kind));
    }
}
