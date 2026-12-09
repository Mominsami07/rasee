using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Tasks;
using TaskStatus = PersonalExecutive.Domain.Tasks.TaskStatus;

namespace PersonalExecutive.Application.Gmail;

/// <summary>
/// Accepts one proposed action item: the explicit user click is the approval, and the only thing
/// that creates a task. The task is created through the existing <see cref="ITaskService"/> (so its
/// rules and validation are exactly the task API's), and the audit entry names the task id and the
/// source message id only.
/// </summary>
public interface IActionItemService
{
    Task<TaskResponse> AcceptAsync(
        AcceptActionItemRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null);
}

/// <summary>The <see cref="IActionItemService"/> implementation.</summary>
public sealed class ActionItemService(ITaskService tasks, IAuditLog auditLog) : IActionItemService
{
    public const string AuditAction = "gmail.action_item.accepted";

    public const string AuditActor = "user";

    public async Task<TaskResponse> AcceptAsync(
        AcceptActionItemRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        // All errors at once: the task fields (title, due date, notes length) and the message id.
        var accepted = EmailDraftValidators.ValidateAcceptedActionItem(
            request.Title,
            request.DueDate,
            request.Notes,
            request.SourceMessageId,
            bindingErrors);

        var task = await tasks.CreateAsync(
            new CreateTaskRequest
            {
                Title = accepted.Title,
                Description = accepted.Notes,
                DueDate = accepted.DueDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                Status = TaskStatus.Todo.ToString(),
            },
            cancellationToken);

        await auditLog.RecordAsync(
            new AuditEntry(AuditActor, AuditAction, task.Id.ToString(), "created", $$"""{"sourceMessageId":"{{accepted.SourceMessageId}}"}"""),
            cancellationToken);

        return task;
    }
}
