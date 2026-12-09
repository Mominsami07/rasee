using PersonalExecutive.Application.Assistant;

namespace PersonalExecutive.UnitTests.Assistant;

/// <summary>
/// Builds a scoped <see cref="ToolRegistry"/> by hand for unit tests: the definitions come from the
/// given tools (as the singleton catalogue would), so a test never needs a service container.
/// </summary>
internal static class TestToolRegistry
{
    public static ToolRegistry Create(IEnumerable<IAssistantTool> tools)
    {
        var list = tools.ToArray();
        var catalog = new AssistantToolCatalog(
            list.Select(tool => new AssistantToolDefinition(tool.Name, tool.Description, tool.ParametersJson, tool.Risk)));
        return new ToolRegistry(catalog, list);
    }
}
