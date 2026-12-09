using PersonalExecutive.Application.Assistant;

namespace PersonalExecutive.Api.Modules.Assistant;

/// <summary>
/// The action endpoints of the assistant (<c>/api/assistant</c>): the actions of a conversation and
/// the user's decision on a pending one. The decision never accepts arguments from the client: the
/// server executes exactly the stored, validated arguments.
/// </summary>
public static class AssistantActionEndpoints
{
    public static RouteGroupBuilder MapAssistantActionEndpoints(this RouteGroupBuilder group)
    {
        ArgumentNullException.ThrowIfNull(group);

        group.MapGet("/conversations/{id:guid}/actions", ListActionsAsync)
            .WithName("ListAssistantActions")
            .WithSummary("Every recorded tool action of a conversation, newest first.")
            .Produces<IReadOnlyList<AssistantActionResponse>>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/actions/{id:guid}/approve", ApproveAsync)
            .WithName("ApproveAssistantAction")
            .WithSummary("Approves a pending action and executes its stored arguments exactly once.")
            .Produces<AssistantActionResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/actions/{id:guid}/reject", RejectAsync)
            .WithName("RejectAssistantAction")
            .WithSummary("Rejects a pending action; nothing is executed.")
            .Produces<AssistantActionResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return group;
    }

    private static async Task<IResult> ListActionsAsync(Guid id, IConversationService conversations, CancellationToken cancellationToken)
    {
        var actions = await conversations.ListActionsAsync(id, cancellationToken);
        return actions is null ? ConversationNotFound(id) : TypedResults.Ok(actions);
    }

    private static Task<IResult> ApproveAsync(Guid id, IApprovalService approvals, CancellationToken cancellationToken) =>
        DecideAsync(id, approvals.ApproveAsync, cancellationToken);

    private static Task<IResult> RejectAsync(Guid id, IApprovalService approvals, CancellationToken cancellationToken) =>
        DecideAsync(id, approvals.RejectAsync, cancellationToken);

    private static async Task<IResult> DecideAsync(
        Guid id,
        Func<Guid, CancellationToken, Task<ApprovalResult>> decide,
        CancellationToken cancellationToken)
    {
        var result = await decide(id, cancellationToken);
        if (result.Action is { } action)
        {
            return TypedResults.Ok(AssistantActionMapping.ToResponse(action));
        }

        return result.Failure == ApprovalFailure.NotFound
            ? TypedResults.Problem(
                title: "Action not found.",
                detail: $"No assistant action with id '{id}' exists.",
                statusCode: StatusCodes.Status404NotFound)
            : TypedResults.Problem(
                title: "Action is not pending approval.",
                detail: "The action was already approved or rejected; it cannot be decided again.",
                statusCode: StatusCodes.Status409Conflict);
    }

    private static IResult ConversationNotFound(Guid id) =>
        TypedResults.Problem(
            title: "Conversation not found.",
            detail: $"No conversation with id '{id}' exists.",
            statusCode: StatusCodes.Status404NotFound);
}
