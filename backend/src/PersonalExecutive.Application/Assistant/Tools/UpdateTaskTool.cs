using System.Globalization;
using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Domain.Assistant;

namespace PersonalExecutive.Application.Assistant.Tools;

/// <summary>
/// <c>update_task</c> (requires approval): changes fields of an existing task. A null argument
/// means "leave it unchanged", so the current task is read and merged into a full
/// <see cref="UpdateTaskRequest"/>, which <see cref="TaskService.UpdateAsync"/> validates with the
/// same rules as <c>PUT /api/tasks/{id}</c> (the merged request is validated when prepared, so an
/// invalid field fails before the user is asked to approve anything).
/// <para>
/// The stored arguments are the full merged values (not the partial ones), so approving later
/// changes exactly what the user saw in the approval card, even if the task changed meanwhile.
/// </para>
/// </summary>
public sealed class UpdateTaskTool(ITaskService tasks, ICategoryService categories) : IApprovalRequiredTool
{
    private readonly ITaskService _tasks = tasks ?? throw new ArgumentNullException(nameof(tasks));
    private readonly ICategoryService _categories = categories ?? throw new ArgumentNullException(nameof(categories));

    /// <summary>The metadata of the tool (no dependencies): what the singleton catalogue holds.</summary>
    public static AssistantToolDefinition Definition { get; } = new(
        "update_task",
        "Changes fields of an existing task. It does NOT run immediately: the user must approve it in the app first. " +
        "Pass null for a field to keep it unchanged. categoryName must be an existing category or null to keep the current one.",
        ToolSchema.Object()
            .RequiredString("id", "The id (GUID) of the task to change.")
            .OptionalString("title", "The new title, or null to keep it.")
            .OptionalString("description", "The new description, or null to keep it.")
            .OptionalString("priority", $"The new priority, or null to keep it. {TaskToolHelpers.PriorityValues}")
            .OptionalString("status", $"The new status, or null to keep it. {TaskToolHelpers.StatusValues}")
            .OptionalString("dueDate", "The new due date (yyyy-MM-dd), or null to keep it.")
            .OptionalString("categoryName", "The new category by exact existing name (case-insensitive), or null to keep it.")
            .ToJson(),
        ToolRisk.RequiresApproval);

    public string Name => Definition.Name;

    public string Description => Definition.Description;

    public ToolRisk Risk => Definition.Risk;

    public string ParametersJson => Definition.ParametersJson;

    /// <summary>Validates the merge without writing anything; the merged task is the stored argument.</summary>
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

        var current = await _tasks.GetByIdAsync(id!.Value, cancellationToken);
        if (current is null)
        {
            return ToolResult.Failed(TaskToolHelpers.TaskNotFound(id.Value));
        }

        Guid? categoryId = current.CategoryId;
        var categoryName = arguments.OptionalString("categoryName");
        if (!string.IsNullOrWhiteSpace(categoryName) && !arguments.HasErrorFor("categoryName"))
        {
            var existing = (await _categories.ListAsync(cancellationToken))
                .Where(category => string.Equals(category.Name, categoryName.Trim(), StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (existing.Length == 0)
            {
                arguments.Add("categoryName", $"Unknown category '{categoryName.Trim()}'. It must be one of the existing categories.");
            }
            else
            {
                categoryId = existing[0].Id;
            }
        }

        var merged = new UpdateTaskRequest
        {
            Title = arguments.OptionalString("title") ?? current.Title,
            Description = arguments.OptionalString("description") ?? current.Description,
            Priority = arguments.OptionalString("priority") ?? EnumText.ToWireName(current.Priority),
            Status = arguments.OptionalString("status") ?? EnumText.ToWireName(current.Status),
            DueDate = arguments.OptionalString("dueDate") ?? current.DueDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            CategoryId = categoryId,
        };

        // Validate with the same rules TaskService.UpdateAsync applies (the validator it uses),
        // without writing anything: nothing may change before the user approves.
        try
        {
            TaskValidators.ValidateTaskInput(
                merged.Title,
                merged.Description,
                merged.Status,
                merged.Priority,
                merged.DueDate,
                merged.CategoryId,
                categoryExists: true,
                arguments.HasErrors ? arguments.ToDictionary() : null);
        }
        catch (Common.ValidationException exception)
        {
            arguments.AddRange(exception.Errors);
            return ToolResult.Failed("The arguments are invalid.", arguments.ToDictionary());
        }

        var stored = TaskToolHelpers.ToJson(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("id", id.Value);
            writer.WriteString("title", merged.Title);
            if (merged.Description is null)
            {
                writer.WriteNull("description");
            }
            else
            {
                writer.WriteString("description", merged.Description);
            }

            writer.WriteString("priority", merged.Priority);
            writer.WriteString("status", merged.Status);
            if (merged.DueDate is null)
            {
                writer.WriteNull("dueDate");
            }
            else
            {
                writer.WriteString("dueDate", merged.DueDate);
            }

            if (merged.CategoryId is null)
            {
                writer.WriteNull("categoryId");
            }
            else
            {
                writer.WriteString("categoryId", merged.CategoryId.Value);
            }

            writer.WriteEndObject();
        });

        return ToolResult.PendingApproval($"Update task '{current.Title}': {DescribeChanges(current, merged)}")
            with
            { Data = TaskToolHelpers.Element(stored) };
    }

    /// <summary>Runs the update with the stored (merged) arguments after the user approved.</summary>
    public async Task<ToolResult> ExecuteAsync(ToolArguments arguments, CancellationToken cancellationToken) =>
        await TaskToolHelpers.RunAsync(arguments, async () =>
        {
            var id = arguments.RequiredGuid("id");
            arguments.ThrowIfAny();

            var updated = await _tasks.UpdateAsync(
                id!.Value,
                new UpdateTaskRequest
                {
                    Title = arguments.OptionalString("title"),
                    Description = arguments.OptionalString("description"),
                    Priority = arguments.OptionalString("priority"),
                    Status = arguments.OptionalString("status"),
                    DueDate = arguments.OptionalString("dueDate"),
                    CategoryId = arguments.OptionalGuid("categoryId"),
                },
                cancellationToken,
                arguments.HasErrors ? arguments.ToDictionary() : null);

            if (updated is null)
            {
                return ToolResult.Failed(TaskToolHelpers.TaskNotFound(id.Value));
            }

            return ToolResult.Success(
                TaskToolHelpers.Compact(updated),
                $"Task '{updated.Title}' updated.");
        });

    private static string DescribeChanges(TaskResponse current, UpdateTaskRequest merged)
    {
        var changes = new List<string>();
        if (merged.Title != current.Title)
        {
            changes.Add($"title '{current.Title}' -> '{merged.Title}'");
        }

        if (merged.Description != current.Description)
        {
            changes.Add("description");
        }

        if (merged.Priority != EnumText.ToWireName(current.Priority))
        {
            changes.Add($"priority {EnumText.ToWireName(current.Priority)} -> {merged.Priority}");
        }

        if (merged.Status != EnumText.ToWireName(current.Status))
        {
            changes.Add($"status {EnumText.ToWireName(current.Status)} -> {merged.Status}");
        }

        var dueDate = current.DueDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (merged.DueDate != dueDate)
        {
            changes.Add($"due date {dueDate ?? "none"} -> {merged.DueDate ?? "none"}");
        }

        if (merged.CategoryId != current.CategoryId)
        {
            changes.Add("category");
        }

        return changes.Count == 0 ? "no change" : string.Join(", ", changes);
    }
}
