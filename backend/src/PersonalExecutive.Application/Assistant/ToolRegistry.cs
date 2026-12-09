namespace PersonalExecutive.Application.Assistant;

/// <summary>
/// The executable tools of one request scope, indexed by name: the scoped half of the tool system.
/// The definitions (name, description, schema, risk) live in the singleton
/// <see cref="AssistantToolCatalog"/>; this class only holds the <see cref="IAssistantTool"/>
/// instances of the current scope, so a tool instance (and the <c>DbContext</c> it uses) is never
/// captured by a longer-lived service.
/// </summary>
public sealed class ToolRegistry
{
    private readonly Dictionary<string, IAssistantTool> _tools;
    private readonly AssistantToolCatalog _catalog;

    public ToolRegistry(AssistantToolCatalog catalog, IEnumerable<IAssistantTool> tools)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        ArgumentNullException.ThrowIfNull(tools);

        _tools = tools.ToDictionary(tool => tool.Name, StringComparer.Ordinal);
    }

    /// <summary>The definitions of all tools (from the singleton catalogue).</summary>
    public IReadOnlyList<AssistantToolDefinition> Definitions => _catalog.All;

    /// <summary>Every executable tool of this scope.</summary>
    public IReadOnlyCollection<IAssistantTool> All => _tools.Values;

    /// <summary>The executable tool with that name, or null when no tool has it.</summary>
    public IAssistantTool? Find(string name) =>
        name is not null && _tools.TryGetValue(name, out var tool) ? tool : null;

    /// <summary>The tools as the provider-neutral definitions passed to the AI provider.</summary>
    public IReadOnlyList<AiToolDefinition> ToDefinitions() => _catalog.ToAiDefinitions();

    /// <summary>
    /// Checks one schema against the strict rules: the root is an object, every object has
    /// <c>"additionalProperties": false</c>, every declared property is listed in
    /// <c>required</c> (and nothing else is), and <c>type</c> values are strings or lists of strings.
    /// Nested objects (in <c>properties</c> or <c>items</c>) are checked too. Empty means valid.
    /// </summary>
    public static IReadOnlyList<string> ValidateStrictSchema(string parametersJson) =>
        AssistantToolCatalog.ValidateStrictSchema(parametersJson);
}
