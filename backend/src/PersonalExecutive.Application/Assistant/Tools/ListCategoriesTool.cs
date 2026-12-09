using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Domain.Assistant;

namespace PersonalExecutive.Application.Assistant.Tools;

/// <summary><c>list_categories</c> (read): every category, so the model can resolve a name before creating a task.</summary>
public sealed class ListCategoriesTool(ICategoryService categories) : IAssistantTool
{
    private readonly ICategoryService _categories = categories ?? throw new ArgumentNullException(nameof(categories));

    /// <summary>The metadata of the tool (no dependencies): what the singleton catalogue holds.</summary>
    public static AssistantToolDefinition Definition { get; } = new(
        "list_categories",
        "Lists the user's task categories (id, name, color).",
        ToolSchema.Object().ToJson(),
        ToolRisk.Read);

    public string Name => Definition.Name;

    public string Description => Definition.Description;

    public ToolRisk Risk => Definition.Risk;

    public string ParametersJson => Definition.ParametersJson;

    public async Task<ToolResult> ExecuteAsync(ToolArguments arguments, CancellationToken cancellationToken) =>
        await TaskToolHelpers.RunAsync(arguments, async () =>
        {
            var categories = await _categories.ListAsync(cancellationToken);

            var json = TaskToolHelpers.ToJson(writer =>
            {
                writer.WriteStartObject();
                writer.WriteStartArray("items");
                foreach (var category in categories)
                {
                    writer.WriteStartObject();
                    writer.WriteString("id", category.Id);
                    writer.WriteString("name", category.Name);
                    if (category.Color is { } color)
                    {
                        writer.WriteString("color", color);
                    }
                    else
                    {
                        writer.WriteNull("color");
                    }

                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            });

            return ToolResult.Success(TaskToolHelpers.Element(json), $"{categories.Count} category(ies).");
        });
}
