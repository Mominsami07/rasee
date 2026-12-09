using PersonalExecutive.Application.Gmail;
using PersonalExecutive.Application.Google;

namespace PersonalExecutive.Api.Modules.Gmail;

/// <summary>
/// Minimal API route group for the Gmail reads (<c>/api/gmail</c>, D-009):
/// <c>GET /messages</c>, <c>GET /messages/{id}</c> and <c>GET /threads/{id}</c>. Endpoints only
/// translate HTTP to application calls; the query is validated in the Application layer (all
/// errors at once) and the client's exceptions are mapped here to problem details.
/// </summary>
public static class GmailEndpoints
{
    public static RouteGroupBuilder MapGmailEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var group = endpoints.MapGroup("/api/gmail").WithTags("Gmail");

        group.MapGet("/messages", ListAsync)
            .WithName("ListGmailMessages")
            .WithSummary("Lists the inbox (or one label, or a Gmail search) with local importance; metadata only.")
            .Produces<GmailListResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapGet("/messages/{id}", GetMessageAsync)
            .WithName("GetGmailMessage")
            .WithSummary("One message with its plain text body and attachment metadata (attachments are never downloaded).")
            .Produces<GmailMessageResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapGet("/threads/{id}", GetThreadAsync)
            .WithName("GetGmailThread")
            .WithSummary("One thread with its messages, oldest first.")
            .Produces<GmailThreadResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapGmailAiEndpoints();

        return group;
    }

    private static async Task<IResult> ListAsync(
        string? q,
        string? label,
        string? max,
        string? pageToken,
        IGmailService gmail,
        CancellationToken cancellationToken)
    {
        var query = GmailQueryValidator.Validate(q, label, max, pageToken);

        // The account address of the status page is filled by the service itself, after the list
        // and only when it is missing (best effort): the list is the request that can fail.
        return await WithGmailErrors(async () => TypedResults.Ok(await gmail.ListAsync(query, cancellationToken)));
    }

    private static async Task<IResult> GetMessageAsync(
        string id,
        IGmailService gmail,
        CancellationToken cancellationToken)
    {
        if (!GmailIds.IsValid(id))
        {
            return InvalidId(id);
        }

        return await WithGmailErrors(async () =>
        {
            var message = await gmail.GetMessageAsync(id, cancellationToken);
            return message is null ? NotFound("Message", id) : TypedResults.Ok(message);
        });
    }

    private static async Task<IResult> GetThreadAsync(
        string id,
        IGmailService gmail,
        CancellationToken cancellationToken)
    {
        if (!GmailIds.IsValid(id))
        {
            return InvalidId(id);
        }

        return await WithGmailErrors(async () =>
        {
            var thread = await gmail.GetThreadAsync(id, cancellationToken);
            return thread is null ? NotFound("Thread", id) : TypedResults.Ok(thread);
        });
    }

    /// <summary>
    /// One mapping for every Gmail failure: not connected or reconnect needed is 409 (never 500),
    /// an unavailable Gmail is 503. The exception message is already safe to show.
    /// </summary>
    internal static async Task<IResult> WithGmailErrors(Func<Task<IResult>> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        try
        {
            return await action();
        }
        catch (Exception exception) when (MapGmailException(exception) is { } mapped)
        {
            return mapped;
        }
    }

    /// <summary>
    /// The problem details of a Gmail/Google failure, or null when the exception is not one of
    /// them (then it keeps propagating to the global handler). Shared with the email AI endpoints.
    /// </summary>
    internal static IResult? MapGmailException(Exception exception) => exception switch
    {
        GoogleNotConfiguredException => Problem("Google is not connected.", exception.Message, StatusCodes.Status409Conflict),
        GoogleReconnectRequiredException => Problem("Google reconnect needed.", exception.Message, StatusCodes.Status409Conflict),

        // A temporary token endpoint failure is the same as Gmail being unavailable.
        GoogleTokenException => Problem("Gmail is unavailable.", exception.Message, StatusCodes.Status503ServiceUnavailable),
        GmailUnavailableException => Problem("Gmail is unavailable.", exception.Message, StatusCodes.Status503ServiceUnavailable),
        _ => null,
    };

    /// <summary>A bad id: 1..64 characters of [A-Za-z0-9], reported as a field error.</summary>
    private static IResult InvalidId(string id) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            [GmailFieldNames.Id] = [$"Message and thread ids are 1 to {GmailIds.MaxLength} characters of letters and digits."],
        });

    private static IResult NotFound(string kind, string id) =>
        Problem($"{kind} not found.", $"No {kind.ToLowerInvariant()} with id '{id}' exists.", StatusCodes.Status404NotFound);

    private static IResult Problem(string title, string detail, int statusCode) =>
        TypedResults.Problem(title: title, detail: detail, statusCode: statusCode);
}
