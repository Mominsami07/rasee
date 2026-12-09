using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Domain.Assistant;

namespace PersonalExecutive.Application.Assistant.Tools;

/// <summary><c>get_task</c> (read): one task by id, compact, or a clear "not found" failure.</summary>
public sealed class GetTaskTool(ITaskService tasks) : IAssistantTool
{
    private readonly ITaskService _tasks = tasks ?? throw new ArgumentNullException(nameof(tasks));

    /// <summary>The metadata of the tool (no dependencies): what the singleton catalogue holds.</summary>
    public static AssistantToolDefinition Definition { get; } = new(
        "get_task",
        "Gets one task by id (compact: id, title, status, priority, due date, category name).",
        ToolSchema.Object()
            .RequiredString("id", "The id (GUID) of the task.")
            .ToJson(),
        ToolRisk.Read);

    public string Name => Definition.Name;

    public string Description => Definition.Description;

    public ToolRisk Risk => Definition.Risk;

    public string ParametersJson => Definition.ParametersJson;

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

            return ToolResult.Success(TaskToolHelpers.Compact(task), $"Task '{task.Title}'.");
        });
}
