using System.Globalization;
using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Domain.Assistant;

namespace PersonalExecutive.Application.Assistant.Tools;

/// <summary>
/// <c>set_task_status</c> (requires approval): changes only the status of a task, through
/// <see cref="TaskService.ChangeStatusAsync"/> (the same rules as <c>PATCH /api/tasks/{id}/status</c>,
/// including CompletedAt on Done). The status is validated when prepared, so an unknown value is
/// reported before the user is asked.
/// </summary>
public sealed class SetTaskStatusTool(ITaskService tasks) : IApprovalRequiredTool
{
    private readonly ITaskService _tasks = tasks ?? throw new ArgumentNullException(nameof(tasks));

    /// <summary>The metadata of the tool (no dependencies): what the singleton catalogue holds.</summary>
    public static AssistantToolDefinition Definition { get; } = new(
        "set_task_status",
        "Changes the status of an existing task. It does NOT run immediately: the user must approve it in the app first.",
        ToolSchema.Object()
            .RequiredString("id", "The id (GUID) of the task.")
            .RequiredString("status", $"The new status. {TaskToolHelpers.StatusValues}")
            .ToJson(),
        ToolRisk.RequiresApproval);

    public string Name => Definition.Name;

    public string Description => Definition.Description;

    public ToolRisk Risk => Definition.Risk;

    public string ParametersJson => Definition.ParametersJson;

    public async Task<ToolResult> PrepareAsync(ToolArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        if (arguments.HasErrors)
        {
            return ToolResult.Failed("The arguments are invalid.", arguments.ToDictionary());
        }

        var id = arguments.RequiredGuid("id");
        var status = arguments.RequiredString("status");
        if (!arguments.HasErrors)
        {
            try
            {
                TaskValidators.ValidateStatusChange(status, null);
            }
            catch (Common.ValidationException exception)
            {
                arguments.AddRange(exception.Errors);
            }
        }

        if (arguments.HasErrors)
        {
            return ToolResult.Failed("The arguments are invalid.", arguments.ToDictionary());
        }

        var task = await _tasks.GetByIdAsync(id!.Value, cancellationToken);
        if (task is null)
        {
            return ToolResult.Failed(TaskToolHelpers.TaskNotFound(id.Value));
        }

        var stored = TaskToolHelpers.ToJson(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("id", id.Value);
            writer.WriteString("status", status);
            writer.WriteString("title", task.Title);
            writer.WriteEndObject();
        });

        return ToolResult.PendingApproval($"Set the status of task '{task.Title}' to '{status}'.")
            with
            { Data = TaskToolHelpers.Element(stored) };
    }

    public async Task<ToolResult> ExecuteAsync(ToolArguments arguments, CancellationToken cancellationToken) =>
        await TaskToolHelpers.RunAsync(arguments, async () =>
        {
            var id = arguments.RequiredGuid("id");
            var status = arguments.RequiredString("status");
            arguments.ThrowIfAny();

            var updated = await _tasks.ChangeStatusAsync(
                id!.Value,
                new ChangeTaskStatusRequest { Status = status },
                cancellationToken);

            if (updated is null)
            {
                return ToolResult.Failed(TaskToolHelpers.TaskNotFound(id.Value));
            }

            return ToolResult.Success(
                TaskToolHelpers.Compact(updated),
                $"Task '{updated.Title}' is now {EnumText.ToWireName(updated.Status)}.");
        });
}
