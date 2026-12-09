using System.Globalization;
using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Domain.Assistant;

namespace PersonalExecutive.Application.Assistant.Tools;

/// <summary>
/// <c>list_tasks</c> (read): the task list with the same filters as <c>GET /api/tasks</c>, at most
/// <see cref="MaxItems"/> compact items. It reuses <see cref="TaskQueryValidator"/> through
/// <see cref="ITaskService.ListAsync"/> (page and page size are the only values it sets itself), so
/// an invalid filter is reported exactly like the REST API reports it.
/// </summary>
public sealed class ListTasksTool(ITaskService tasks) : IAssistantTool
{
    public const int MaxItems = 50;

    private readonly ITaskService _tasks = tasks ?? throw new ArgumentNullException(nameof(tasks));

    /// <summary>The metadata of the tool (no dependencies): what the singleton catalogue holds.</summary>
    public static AssistantToolDefinition Definition { get; } = new(
        "list_tasks",
        $"Lists the user's tasks, at most {MaxItems} compact items (id, title, status, priority, due date, category name), " +
        "optionally filtered by status, priority, overdue, search text, or a due-date range. Use it before answering " +
        "questions about tasks or before changing one when you do not know its id.",
        ToolSchema.Object()
            .OptionalString("status", $"Only tasks with this status. {TaskToolHelpers.StatusValues}")
            .OptionalString("priority", $"Only tasks with this priority. {TaskToolHelpers.PriorityValues}")
            .OptionalBool("overdue", "true: only overdue tasks (due before today, not done or cancelled); false: not overdue; null: any.")
            .OptionalString("search", "Case-insensitive text found in the title or the description.")
            .OptionalString("dueFrom", "Only tasks due on or after this date (yyyy-MM-dd).")
            .OptionalString("dueTo", "Only tasks due on or before this date (yyyy-MM-dd).")
            .ToJson(),
        ToolRisk.Read);

    public string Name => Definition.Name;

    public string Description => Definition.Description;

    public ToolRisk Risk => Definition.Risk;

    public string ParametersJson => Definition.ParametersJson;

    public async Task<ToolResult> ExecuteAsync(ToolArguments arguments, CancellationToken cancellationToken) =>
        await TaskToolHelpers.RunAsync(arguments, async () =>
        {
            var overdue = arguments.OptionalBool("overdue");

            var page = await _tasks.ListAsync(
                new TaskQueryRequest(
                    arguments.OptionalString("status"),
                    arguments.OptionalString("priority"),
                    CategoryId: null,
                    arguments.OptionalString("dueFrom"),
                    arguments.OptionalString("dueTo"),
                    overdue is null ? null : (overdue.Value ? "true" : "false"),
                    arguments.OptionalString("search"),
                    SortBy: null,
                    SortDir: null,
                    Page: "1",
                    PageSize: MaxItems.ToString(CultureInfo.InvariantCulture)),
                cancellationToken);

            var json = TaskToolHelpers.ToJson(writer =>
            {
                writer.WriteStartObject();
                writer.WriteStartArray("items");
                foreach (var item in page.Items)
                {
                    TaskToolHelpers.WriteCompact(writer, item);
                }

                writer.WriteEndArray();
                writer.WriteNumber("totalCount", page.TotalCount);
                writer.WriteBoolean("truncated", page.TotalCount > page.Items.Count);
                writer.WriteEndObject();
            });

            var message = page.Items.Count == 0
                ? "No task matches."
                : $"{page.Items.Count} task(s) returned{(page.TotalCount > page.Items.Count ? $" of {page.TotalCount}" : string.Empty)}.";

            return ToolResult.Success(TaskToolHelpers.Element(json), message);
        });
}
