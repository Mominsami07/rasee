namespace PersonalExecutive.Application.Assistant.Tools;

/// <summary>
/// The metadata of every task tool, in one place: the singleton
/// <see cref="AssistantToolCatalog"/> is built from this list (definitions only, never an
/// instance), while the executable tools are registered scoped. The startup check compares the two
/// sides so the lists cannot drift apart.
/// </summary>
public static class AssistantToolDefinitions
{
    public static IReadOnlyList<AssistantToolDefinition> All { get; } =
    [
        ListTasksTool.Definition,
        GetTaskTool.Definition,
        ListCategoriesTool.Definition,
        CreateTaskTool.Definition,
        UpdateTaskTool.Definition,
        SetTaskStatusTool.Definition,
        DeleteTaskTool.Definition,
        GetBusyTimesTool.Definition,
        ProposeCalendarEventTool.Definition,
        RememberTool.Definition,
    ];
}
