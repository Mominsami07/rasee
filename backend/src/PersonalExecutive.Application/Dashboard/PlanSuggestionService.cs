using Microsoft.Extensions.Logging;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Domain.Dashboard;
using PersonalExecutive.Domain.Tasks;

namespace PersonalExecutive.Application.Dashboard;

/// <summary>
/// The approval gate of one plan suggestion (D-014, the single-use rule of D-011): reject, or
/// approve, which is the only path that changes a task.
/// <para>
/// Approve claims the suggestion with one atomic conditional update (<c>Proposed</c> →
/// <c>Approving</c>) <b>before</b> calling the task service, so two parallel approves change the
/// task at most once (the loser gets 409). The change goes through the existing
/// <see cref="ITaskService"/>: a priority or due-date change is an update that keeps the other
/// fields, a status change is its own validated call. The status becomes <c>Applied</c> only when
/// the task service returned a task; a missing task is <c>Failed</c> with <c>task_not_found</c>,
/// a rejected value <c>Failed</c> with <c>invalid_value</c> (never a made-up success).
/// </para>
/// </summary>
public interface IPlanSuggestionService
{
    /// <summary>Applies one suggestion to its task exactly once.</summary>
    Task<PlanSuggestionDecisionResult> ApproveAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The user's refusal: nothing changes in the tasks.</summary>
    Task<PlanSuggestionDecisionResult> RejectAsync(Guid id, CancellationToken cancellationToken);
}

/// <summary>The <see cref="IPlanSuggestionService"/> implementation.</summary>
public sealed class PlanSuggestionService(
    IDailyPlanRepository plans,
    ITaskService taskService,
    IClock clock,
    ILogger<PlanSuggestionService> logger) : IPlanSuggestionService
{
    public const string AppliedMessage = "Change applied to the task.";

    public const string FailedMessage = "The change was not applied to the task.";

    public const string RejectedMessage = "The suggestion was rejected. Nothing changed in your tasks.";

    public const string TaskNotFoundErrorCode = "task_not_found";

    public const string InvalidValueErrorCode = "invalid_value";

    public async Task<PlanSuggestionDecisionResult> ApproveAsync(Guid id, CancellationToken cancellationToken)
    {
        // The claim: one conditional UPDATE. The second of two parallel approves changes 0 rows.
        if (!await plans.TryTransitionSuggestionAsync(
                id, PlanSuggestionStatus.Proposed, PlanSuggestionStatus.Approving, clock.UtcNow, stampDecision: false, cancellationToken))
        {
            return await ExplainAsync(id, cancellationToken);
        }

        var suggestion = await plans.GetSuggestionAsync(id, cancellationToken)
            ?? throw new InvalidOperationException("The claimed suggestion disappeared.");

        string? errorCode;
        try
        {
            errorCode = await ApplyAsync(suggestion, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Any other failure: the change is not known to be applied, so it is failed with a fixed
            // code (never the exception message) and the error is rethrown to the API's handling.
            await plans.SetSuggestionOutcomeAsync(
                id, PlanSuggestionStatus.Failed, InvalidValueErrorCode, clock.UtcNow, CancellationToken.None);

            logger.LogWarning(
                "Plan suggestion {SuggestionId}: unknown outcome ({ExceptionType}).",
                id,
                exception.GetType().Name);
            throw;
        }
        catch (OperationCanceledException)
        {
            // The request was cancelled while the task was being changed: the row must not stay
            // "approving" forever.
            await plans.SetSuggestionOutcomeAsync(
                id, PlanSuggestionStatus.Failed, InvalidValueErrorCode, clock.UtcNow, CancellationToken.None);
            throw;
        }

        await plans.SetSuggestionOutcomeAsync(id, errorCode is null ? PlanSuggestionStatus.Applied : PlanSuggestionStatus.Failed, errorCode, clock.UtcNow, cancellationToken);

        logger.LogInformation(
            "Plan suggestion {SuggestionId}: {Outcome} ({Kind}).",
            id,
            errorCode is null ? "applied" : "failed",
            suggestion.Kind);

        return PlanSuggestionDecisionResult.Success(new PlanSuggestionDecisionResponse(
            id,
            errorCode is null ? PlanSuggestionStatus.Applied : PlanSuggestionStatus.Failed,
            errorCode,
            errorCode is null ? AppliedMessage : FailedMessage));
    }

    public async Task<PlanSuggestionDecisionResult> RejectAsync(Guid id, CancellationToken cancellationToken)
    {
        // The claim: Proposed -> Rejected, atomically; anything else is a 409 and changes nothing.
        if (!await plans.TryTransitionSuggestionAsync(
                id, PlanSuggestionStatus.Proposed, PlanSuggestionStatus.Rejected, clock.UtcNow, stampDecision: true, cancellationToken))
        {
            return await ExplainAsync(id, cancellationToken);
        }

        return PlanSuggestionDecisionResult.Success(
            new PlanSuggestionDecisionResponse(id, PlanSuggestionStatus.Rejected, null, RejectedMessage));
    }

    /// <summary>
    /// Applies the stored suggestion through the task service. Returns null on success, or the
    /// error code (the task is gone, or the task service rejected the value).
    /// </summary>
    private async Task<string?> ApplyAsync(PlanSuggestion suggestion, CancellationToken cancellationToken)
    {
        var task = await taskService.GetByIdAsync(suggestion.TaskId, cancellationToken);
        if (task is null)
        {
            return TaskNotFoundErrorCode;
        }

        try
        {
            switch (suggestion.Kind)
            {
                case PlanSuggestionKinds.SetPriority:
                    return await taskService.UpdateAsync(
                        suggestion.TaskId,
                        new UpdateTaskRequest
                        {
                            Title = task.Title,
                            Description = task.Description,
                            Status = task.Status.ToString(),
                            Priority = suggestion.Value,
                            DueDate = task.DueDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                            CategoryId = task.CategoryId,
                        },
                        cancellationToken) is null
                        ? TaskNotFoundErrorCode
                        : null;

                case PlanSuggestionKinds.SetDueDate:
                    return await taskService.UpdateAsync(
                        suggestion.TaskId,
                        new UpdateTaskRequest
                        {
                            Title = task.Title,
                            Description = task.Description,
                            Status = task.Status.ToString(),
                            Priority = task.Priority.ToString(),
                            DueDate = suggestion.Value,
                            CategoryId = task.CategoryId,
                        },
                        cancellationToken) is null
                        ? TaskNotFoundErrorCode
                        : null;

                case PlanSuggestionKinds.SetStatus:
                    return await taskService.ChangeStatusAsync(
                        suggestion.TaskId,
                        new ChangeTaskStatusRequest { Status = suggestion.Value },
                        cancellationToken) is null
                        ? TaskNotFoundErrorCode
                        : null;

                default:
                    return InvalidValueErrorCode;
            }
        }
        catch (ValidationException)
        {
            // The task service re-validated the stored value and refused it (for example a due date
            // that is no longer valid): reported as an invalid value, never as applied.
            return InvalidValueErrorCode;
        }
    }

    /// <summary>Turns a lost race (or a missing id) into the right failure.</summary>
    private async Task<PlanSuggestionDecisionResult> ExplainAsync(Guid id, CancellationToken cancellationToken)
    {
        var existing = await plans.GetSuggestionAsync(id, cancellationToken);
        return existing is null
            ? PlanSuggestionDecisionResult.Fail(PlanSuggestionFailure.NotFound)
            : PlanSuggestionDecisionResult.Fail(PlanSuggestionFailure.NotProposed);
    }
}
