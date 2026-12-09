namespace PersonalExecutive.Application.Assistant;

/// <summary>
/// The startup check of the assistant tools, run by the host after the container is built (inside
/// a created scope). The singleton <see cref="AssistantToolCatalog"/> already validates unique
/// names and strict schemas when it is constructed; this check additionally compares the catalogue
/// with the scoped <see cref="IAssistantTool"/> registrations resolved from the host: every
/// definition has an executable tool with the same name, risk and schema, and no executable tool
/// lacks a definition. A bad schema or a mismatched registration therefore fails startup.
/// </summary>
public static class AssistantToolsStartupCheck
{
    public static void Run(AssistantToolCatalog catalog, IEnumerable<IAssistantTool> executableTools)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(executableTools);

        var definitions = catalog.All;
        var executable = executableTools.ToArray();

        var missing = definitions
            .Where(definition => executable.All(tool => !string.Equals(tool.Name, definition.Name, StringComparison.Ordinal)))
            .Select(definition => definition.Name)
            .ToArray();
        if (missing.Length > 0)
        {
            throw new InvalidOperationException(
                $"No executable assistant tool is registered for: {string.Join(", ", missing)}.");
        }

        var undefined = executable
            .Where(tool => catalog.Find(tool.Name) is null)
            .Select(tool => tool.Name)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (undefined.Length > 0)
        {
            throw new InvalidOperationException(
                $"Assistant tool(s) registered without a definition: {string.Join(", ", undefined)}.");
        }

        var mismatched = executable
            .Where(tool =>
            {
                var definition = catalog.Find(tool.Name)!;
                return definition.Risk != tool.Risk || !string.Equals(definition.ParametersJson, tool.ParametersJson, StringComparison.Ordinal);
            })
            .Select(tool => tool.Name)
            .ToArray();
        if (mismatched.Length > 0)
        {
            throw new InvalidOperationException(
                $"Assistant tool(s) whose definition differs from the executable tool (risk or schema): {string.Join(", ", mismatched)}.");
        }
    }
}
