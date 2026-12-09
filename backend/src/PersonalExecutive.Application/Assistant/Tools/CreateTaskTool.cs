using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Domain.Assistant;

namespace PersonalExecutive.Application.Assistant.Tools;

/// <summary>
/// <c>create_task</c> (write, runs automatically: internal, reversible and audited). Every field is
/// validated by <see cref="TaskService.CreateAsync"/> (the REST rules, reused, not duplicated);
/// <c>categoryName</c> is resolved case-insensitively to an existing category and an unknown name
/// is a field error: the tool never creates categories.
/// </summary>
public sealed class CreateTaskTool(ITaskService tasks, ICategoryService categories) : IAssistantTool
{
    private readonly ITaskService _tasks = tasks ?? throw new ArgumentNullException(nameof(tasks));
    private readonly ICategoryService _categories = categories ?? throw new ArgumentNullException(nameof(categories));

    /// <summary>The metadata of the tool (no dependencies): what the singleton catalogue holds.</summary>
    public static AssistantToolDefinition Definition { get; } = new(
        "create_task",
        "Creates a new task and runs immediately. Only title is required; categoryName must be an existing category " +
        "(call list_categories if unsure). It cannot create categories.",
        ToolSchema.Object()
            .RequiredString("title", "The task title (1-200 characters).")
            .OptionalString("description", "The task description (at most 4000 characters).")
            .OptionalString("priority", $"The priority. {TaskToolHelpers.PriorityValues}")
            .OptionalString("status", $"The initial status. {TaskToolHelpers.StatusValues}")
            .OptionalString("dueDate", "The due date (yyyy-MM-dd) or null.")
            .OptionalString("categoryName", "The exact name of an existing category (case-insensitive) or null.")
            .ToJson(),
        ToolRisk.Write);

    public string Name => Definition.Name;

    public string Description => Definition.Description;

    public ToolRisk Risk => Definition.Risk;

    public string ParametersJson => Definition.ParametersJson;

    public async Task<ToolResult> ExecuteAsync(ToolArguments arguments, CancellationToken cancellationToken) =>
        await TaskToolHelpers.RunAsync(arguments, async () =>
        {
            var title = arguments.OptionalString("title");
            var description = arguments.OptionalString("description");
            var priority = arguments.OptionalString("priority");
            var status = arguments.OptionalString("status");
            var dueDate = arguments.OptionalString("dueDate");
            var categoryName = arguments.OptionalString("categoryName");

            Guid? categoryId = null;
            if (!string.IsNullOrWhiteSpace(categoryName) && !arguments.HasErrorFor("categoryName"))
            {
                var existing = (await _categories.ListAsync(cancellationToken))
                    .Where(category => string.Equals(category.Name, categoryName.Trim(), StringComparison.OrdinalIgnoreCase))
                    .ToArray();
                if (existing.Length == 0)
                {
                    arguments.Add("categoryName", $"Unknown category '{categoryName.Trim()}'. It must be one of the existing categories; this tool does not create categories.");
                }
                else
                {
                    categoryId = existing[0].Id;
                }
            }

            var created = await _tasks.CreateAsync(
                new CreateTaskRequest
                {
                    Title = title,
                    Description = description,
                    Priority = priority,
                    Status = status,
                    DueDate = dueDate,
                    CategoryId = categoryId,
                },
                cancellationToken,
                arguments.HasErrors ? arguments.ToDictionary() : null);

            return ToolResult.Success(
                TaskToolHelpers.Compact(created),
                $"Task '{created.Title}' created with id {created.Id}.");
        }, serviceMergesArgumentErrors: true);
}
