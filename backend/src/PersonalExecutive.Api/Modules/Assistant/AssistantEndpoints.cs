using PersonalExecutive.Api.Modules;
using PersonalExecutive.Application.Assistant;

namespace PersonalExecutive.Api.Modules.Assistant;

/// <summary>
/// Minimal API route group for the assistant (<c>/api/assistant</c>): status, conversations and
/// one chat turn. Endpoints only translate HTTP to application calls; validation lives in the
/// Application layer and surfaces as 400 problem details through the global exception handler.
/// </summary>
public static class AssistantEndpoints
{
    public static RouteGroupBuilder MapAssistantEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var group = endpoints.MapGroup("/api/assistant").WithTags("Assistant");

        group.MapGet("/status", Status)
            .WithName("GetAssistantStatus")
            .WithSummary("Reports whether the AI assistant is configured, its model and, if not, why.")
            .Produces<AiProviderStatus>();

        group.MapGet("/conversations", ListAsync)
            .WithName("ListConversations")
            .WithSummary("Lists conversations, most recently changed first.")
            .Produces<IReadOnlyList<ConversationSummaryResponse>>();

        group.MapPost("/conversations", CreateAsync)
            .WithName("CreateConversation")
            .Produces<ConversationResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapGet("/conversations/{id:guid}", GetAsync)
            .WithName("GetConversation")
            .WithSummary("One conversation with its messages in order (tool messages included and marked).")
            .Produces<ConversationResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/conversations/{id:guid}", DeleteAsync)
            .WithName("DeleteConversation")
            .WithSummary("Deletes a conversation and its messages.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/conversations/{id:guid}/messages", SendMessageAsync)
            .WithName("SendAssistantMessage")
            .WithSummary("Sends one user message and returns every message and action stored by the turn.")
            .Produces<SendMessageResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapAssistantActionEndpoints();

        return group;
    }

    private static IResult Status(IAiProvider provider)
    {
        var status = provider.Status;
        return TypedResults.Ok(status);
    }

    private static async Task<IResult> ListAsync(IConversationService conversations, CancellationToken cancellationToken) =>
        TypedResults.Ok(await conversations.ListAsync(cancellationToken));

    private static async Task<IResult> CreateAsync(
        HttpRequest request,
        IConversationService conversations,
        CancellationToken cancellationToken)
    {
        // The whole body is optional: an empty body means "title from the first message".
        CreateConversationRequest? body = null;
        IReadOnlyDictionary<string, string[]>? bindingErrors = null;
        if (request.ContentLength is not (null or 0) || request.Headers.TransferEncoding.Count > 0)
        {
            var read = await JsonBodyReader.ReadAsync<CreateConversationRequest>(request, cancellationToken);
            body = read.Value;
            bindingErrors = read.Errors;
        }

        var created = await conversations.CreateAsync(body, cancellationToken, bindingErrors);
        return TypedResults.Created($"/api/assistant/conversations/{created.Id}", created);
    }

    private static async Task<IResult> GetAsync(Guid id, IConversationService conversations, CancellationToken cancellationToken)
    {
        var conversation = await conversations.GetAsync(id, cancellationToken);
        return conversation is null ? NotFound(id) : TypedResults.Ok(conversation);
    }

    private static async Task<IResult> DeleteAsync(Guid id, IConversationService conversations, CancellationToken cancellationToken) =>
        await conversations.DeleteAsync(id, cancellationToken) ? TypedResults.NoContent() : NotFound(id);

    private static async Task<IResult> SendMessageAsync(
        Guid id,
        HttpRequest request,
        IConversationService conversations,
        CancellationToken cancellationToken)
    {
        // Binding errors go to the service so one response reports type and semantic errors together.
        var body = await JsonBodyReader.ReadAsync<SendMessageRequest>(request, cancellationToken);

        return await WithAiProviderErrors(async () =>
        {
            var result = await conversations.SendMessageAsync(
                id,
                body.Value ?? new SendMessageRequest(),
                cancellationToken,
                body.Errors);
            return result is null ? NotFound(id) : TypedResults.Ok(result);
        });
    }

    /// <summary>
    /// Runs one assistant call and maps a provider failure to problem details (503 or 502). The
    /// exception message is already safe for the user; nothing is stored for a failed turn.
    /// </summary>
    internal static async Task<IResult> WithAiProviderErrors(Func<Task<IResult>> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        try
        {
            return await action();
        }
        catch (AiProviderException exception)
        {
            return AiProviderProblemMapping.ToProblem(exception);
        }
    }

    private static IResult NotFound(Guid id) =>
        TypedResults.Problem(
            title: "Conversation not found.",
            detail: $"No conversation with id '{id}' exists.",
            statusCode: StatusCodes.Status404NotFound);
}
