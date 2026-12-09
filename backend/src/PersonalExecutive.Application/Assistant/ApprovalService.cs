using System.Text.Json;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Domain.Assistant;

namespace PersonalExecutive.Application.Assistant;

/// <summary>Why an approval or rejection could not be applied.</summary>
public enum ApprovalFailure
{
    /// <summary>No action with that id exists (404).</summary>
    NotFound,

    /// <summary>The action is not pending approval any more: already approved or rejected (409).</summary>
    NotPending,
}

/// <summary>The outcome of an approval/rejection call: the action, or the failure reason.</summary>
public sealed record ApprovalResult(AssistantAction? Action, ApprovalFailure? Failure)
{
    public bool IsSuccess => Action is not null;

    public static ApprovalResult Success(AssistantAction action) => new(action, null);

    public static ApprovalResult Fail(ApprovalFailure failure) => new(null, failure);
}

/// <summary>Approve or reject a pending action (the user's decision, never the model's).</summary>
public interface IApprovalService
{
    /// <summary>
    /// Executes the STORED arguments of a pending action once (no arguments come from the client)
    /// and records the outcome. It does not call the model: the outcome reaches it as context on the
    /// next message.
    /// </summary>
    Task<ApprovalResult> ApproveAsync(Guid actionId, CancellationToken cancellationToken);

    /// <summary>Marks a pending action as rejected; nothing is executed.</summary>
    Task<ApprovalResult> RejectAsync(Guid actionId, CancellationToken cancellationToken);
}

/// <summary>
/// The approval rules. The pending -> approved transition is an atomic conditional update
/// (<see cref="IAssistantActionRepository.TryTransitionAsync"/>), claimed before the tool runs, so a
/// second approve (or an approve after reject, even from two parallel requests) executes nothing.
/// <para>
/// After the claim the tool runs with the stored arguments; a success ends as
/// <see cref="AssistantActionStatus.ApprovedExecuted"/> (plus an audit entry), a failure (for example
/// the task was deleted meanwhile) as <see cref="AssistantActionStatus.ApprovalFailed"/> with
/// sanitized errors. A rejection ends as <see cref="AssistantActionStatus.Rejected"/>.
/// </para>
/// </summary>
public sealed class ApprovalService(
    IAssistantActionRepository actions,
    ToolRegistry registry,
    ToolExecutionService toolExecution,
    IClock clock) : IApprovalService
{
    public async Task<ApprovalResult> ApproveAsync(Guid actionId, CancellationToken cancellationToken)
    {
        // One row at a time is the only safe order for two parallel approves: the UPDATE ... WHERE
        // status = 'pending_approval' of the second request affects 0 rows and it stops there.
        var claimed = await actions.TryTransitionAsync(
            actionId,
            AssistantActionStatus.PendingApproval,
            AssistantActionStatus.ApprovedExecuted,
            clock.UtcNow,
            cancellationToken);

        if (!claimed)
        {
            return await ExplainAsync(actionId, cancellationToken);
        }

        var action = await actions.GetByIdAsync(actionId, cancellationToken)
            ?? throw new InvalidOperationException("The claimed action disappeared.");

        var tool = registry.Find(action.ToolName);
        var result = tool is null
            ? ToolResult.Failed("The tool no longer exists.")
            : await ExecuteStoredAsync(tool, action, cancellationToken);

        if (result.Outcome == ToolOutcome.Succeeded)
        {
            await actions.SetResultAsync(actionId, ToolJson.SerializeResult(actionId, result), ToolJson.SerializeErrors(result.Errors), cancellationToken);
            await actions.SaveChangesAsync(cancellationToken);
            await toolExecution.RecordAuditAsync("user-approval", action.ToolName, result, cancellationToken);
        }
        else
        {
            // The claim already recorded the decision; the status now says the execution failed.
            await actions.TryTransitionAsync(
                actionId,
                AssistantActionStatus.ApprovedExecuted,
                AssistantActionStatus.ApprovalFailed,
                action.DecidedAtUtc ?? clock.UtcNow,
                cancellationToken);
            await actions.SetResultAsync(actionId, ToolJson.SerializeResult(actionId, result), ToolJson.SerializeErrors(result.Errors), cancellationToken);
            await actions.SaveChangesAsync(cancellationToken);
        }

        var updated = await actions.GetByIdAsync(actionId, cancellationToken);
        return ApprovalResult.Success(updated ?? action);
    }

    public async Task<ApprovalResult> RejectAsync(Guid actionId, CancellationToken cancellationToken)
    {
        var rejected = await actions.TryTransitionAsync(
            actionId,
            AssistantActionStatus.PendingApproval,
            AssistantActionStatus.Rejected,
            clock.UtcNow,
            cancellationToken);

        if (!rejected)
        {
            return await ExplainAsync(actionId, cancellationToken);
        }

        await actions.SaveChangesAsync(cancellationToken);
        var action = await actions.GetByIdAsync(actionId, cancellationToken);
        return action is null ? ApprovalResult.Fail(ApprovalFailure.NotFound) : ApprovalResult.Success(action);
    }

    /// <summary>
    /// Runs the stored arguments. They were validated before approval, but the world may have changed
    /// (the task deleted, a category renamed), so every failure becomes sanitized errors, never an
    /// exception.
    /// </summary>
    private static async Task<ToolResult> ExecuteStoredAsync(IAssistantTool tool, AssistantAction action, CancellationToken cancellationToken)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(action.Arguments ?? "{}");
        }
        catch (JsonException)
        {
            return ToolResult.Failed(
                "The stored arguments are not valid JSON.",
                new Dictionary<string, string[]> { ["arguments"] = ["The stored arguments are not valid JSON."] });
        }

        using (document)
        {
            try
            {
                return await tool.ExecuteAsync(ToolArguments.From(document.RootElement), cancellationToken);
            }
            catch (Exception)
            {
                // Never exception text (it could hold SQL, a path or a connection string).
                return ToolResult.Failed(ToolJson.InternalErrorMessage);
            }
        }
    }

    /// <summary>Turns a lost race (or a missing id) into the right failure.</summary>
    private async Task<ApprovalResult> ExplainAsync(Guid actionId, CancellationToken cancellationToken)
    {
        var existing = await actions.GetByIdAsync(actionId, cancellationToken);
        return existing is null
            ? ApprovalResult.Fail(ApprovalFailure.NotFound)
            : ApprovalResult.Fail(ApprovalFailure.NotPending);
    }
}
