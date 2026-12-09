namespace PersonalExecutive.Application.Assistant;

/// <summary>
/// An <see cref="IAssistantTool"/> whose calls need the user's approval (its
/// <see cref="IAssistantTool.Risk"/> is <c>RequiresApproval</c>). Nothing is executed when the model
/// calls it: <see cref="PrepareAsync"/> validates the arguments and
/// <see cref="IAssistantTool.ExecuteAsync"/> is only called later by the approval service, with the
/// arguments that were validated and stored with the action.
/// </summary>
public interface IApprovalRequiredTool : IAssistantTool
{
    /// <summary>
    /// Validates the arguments without changing anything (the same validators as the REST API,
    /// plus the existence checks that can be done now). A <see cref="ToolResult"/> with
    /// <see cref="ToolOutcome.PendingApproval"/> carries the normalized arguments to store in
    /// <see cref="ToolResult.Data"/> and a short description of the action in
    /// <see cref="ToolResult.Message"/>; <see cref="ToolOutcome.Failed"/> carries every field error.
    /// </summary>
    Task<ToolResult> PrepareAsync(ToolArguments arguments, CancellationToken cancellationToken);
}
