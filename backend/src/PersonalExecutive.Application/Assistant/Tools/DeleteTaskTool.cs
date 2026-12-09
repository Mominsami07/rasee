using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Domain.Assistant;

namespace PersonalExecutive.Application.Assistant.Tools;

/// <summary>
/// <c>delete_task</c> (requires approval: it destroys data). The task is looked up when prepared so
/// the approval card can name it and a missing id fails early with a clear message; the deletion
/// itself is <see cref="TaskService.DeleteAsync"/> and runs only after approval.
/// </summary>
public sealed class DeleteTaskTool(ITaskService tasks) : IApprovalRequiredTool
{
    private readonly ITaskService _tasks = tasks ?? throw new ArgumentNullException(nameof(tasks));

    /// <summary>The metadata of the tool (no dependencies): what the singleton catalogue holds.</summary>
    public static AssistantToolDefinition Definition { get; } = new(
        "delete_task",
        "Deletes a task permanently. It does NOT run immediately: the user must approve it in the app first.",
        ToolSchema.Object()
            .RequiredString("id", "The id (GUID) of the task to delete.")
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
            writer.WriteString("title", task.Title);
            writer.WriteEndObject();
        });

        return ToolResult.PendingApproval($"Delete task '{task.Title}' ({task.Id}).")
            with
            { Data = TaskToolHelpers.Element(stored) };
    }

    public async Task<ToolResult> ExecuteAsync(ToolArguments arguments, CancellationToken cancellationToken) =>
        await TaskToolHelpers.RunAsync(arguments, async () =>
        {
            var id = arguments.RequiredGuid("id");
            arguments.ThrowIfAny();

            var task = await _tasks.GetByIdAsync(id!.Value, cancellationToken);
            if (task is null)
            {
                return ToolResult.Failed(TaskToolHelpers.TaskNotFound(id.Value));
            }

            var deleted = await _tasks.DeleteAsync(id.Value, cancellationToken);
            if (!deleted)
            {
                return ToolResult.Failed(TaskToolHelpers.TaskNotFound(id.Value));
            }

            return ToolResult.Success(
                TaskToolHelpers.Element(TaskToolHelpers.ToJson(writer =>
                {
                    writer.WriteStartObject();
                    writer.WriteString("id", task.Id);
                    writer.WriteString("title", task.Title);
                    writer.WriteEndObject();
                })),
                $"Task '{task.Title}' deleted.");
        });
}
