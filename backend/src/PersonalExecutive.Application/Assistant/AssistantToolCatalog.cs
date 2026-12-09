using System.Text.Json;
using PersonalExecutive.Domain.Assistant;

namespace PersonalExecutive.Application.Assistant;

/// <summary>
/// What a tool offers to the model, without any dependency: name, description, strict parameter
/// schema and risk. Definitions are metadata only, so they can live in a singleton for the whole
/// lifetime of the process (unlike a tool instance, which uses the database through a scoped
/// <c>DbContext</c>).
/// </summary>
public sealed record AssistantToolDefinition(
    string Name,
    string Description,
    string ParametersJson,
    ToolRisk Risk);

/// <summary>
/// The immutable catalogue of all tool definitions (singleton, no dependencies). It is what the
/// turn sends to the model and what describes an action's risk; the executable tool is resolved
/// per request by name from the scoped <see cref="IAssistantTool"/> registrations.
/// <para>
/// The constructor is the startup check: tool names must be unique and every schema must obey the
/// strict rules of <c>docs/SUBQ_API.md</c>, so a malformed definition fails the host at startup
/// instead of failing the model later. <c>AssistantToolsStartupCheck</c> runs that check.
/// </para>
/// </summary>
public sealed class AssistantToolCatalog
{
    private readonly Dictionary<string, AssistantToolDefinition> _definitions;

    public AssistantToolCatalog(IEnumerable<AssistantToolDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);

        var list = definitions.ToArray();

        var duplicate = list
            .GroupBy(definition => definition.Name, StringComparer.Ordinal)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
        {
            throw new InvalidOperationException($"Tool name '{duplicate.Key}' is registered more than once.");
        }

        var invalid = list
            .SelectMany(definition => ValidateStrictSchema(definition.ParametersJson).Select(error => $"{definition.Name}: {error}"))
            .ToArray();
        if (invalid.Length > 0)
        {
            throw new InvalidOperationException($"Invalid tool schema. {string.Join(" ", invalid)}");
        }

        _definitions = list.ToDictionary(definition => definition.Name, StringComparer.Ordinal);
    }

    /// <summary>Every definition, sorted by name (a stable order for the model and for tests).</summary>
    public IReadOnlyList<AssistantToolDefinition> All =>
        _definitions.Values.OrderBy(definition => definition.Name, StringComparer.Ordinal).ToArray();

    public AssistantToolDefinition? Find(string name) =>
        name is not null && _definitions.TryGetValue(name, out var definition) ? definition : null;

    /// <summary>The definitions in the provider-neutral shape of an AI request.</summary>
    public IReadOnlyList<AiToolDefinition> ToAiDefinitions() =>
        All.Select(definition => new AiToolDefinition(definition.Name, definition.Description, definition.ParametersJson)).ToArray();

    /// <summary>
    /// Checks one schema against the strict rules: the root is an object, every object has
    /// <c>"additionalProperties": false</c>, every declared property is listed in
    /// <c>required</c> (and nothing else is), and <c>type</c> values are strings or lists of strings.
    /// Nested objects (in <c>properties</c> or <c>items</c>) are checked too. Empty means valid.
    /// </summary>
    public static IReadOnlyList<string> ValidateStrictSchema(string parametersJson)
    {
        ArgumentNullException.ThrowIfNull(parametersJson);

        var errors = new List<string>();
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(parametersJson);
        }
        catch (JsonException)
        {
            return ["The parameter schema is not valid JSON."];
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return ["The parameter schema must be a JSON object."];
            }

            if (!root.TryGetProperty("type", out var rootType) || rootType.ValueKind != JsonValueKind.String || rootType.GetString() != "object")
            {
                errors.Add("The root schema must have \"type\": \"object\".");
            }

            ValidateObjectSchema(root, "root", errors);
        }

        return errors;
    }

    private static void ValidateObjectSchema(JsonElement schema, string path, List<string> errors)
    {
        if (!schema.TryGetProperty("additionalProperties", out var additional) || additional.ValueKind != JsonValueKind.False)
        {
            errors.Add($"{path}: \"additionalProperties\" must be false.");
        }

        var required = new HashSet<string>(StringComparer.Ordinal);
        if (schema.TryGetProperty("required", out var requiredElement))
        {
            if (requiredElement.ValueKind != JsonValueKind.Array)
            {
                errors.Add($"{path}: \"required\" must be an array.");
            }
            else
            {
                foreach (var item in requiredElement.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.String)
                    {
                        errors.Add($"{path}: every entry of \"required\" must be a string.");
                    }
                    else
                    {
                        required.Add(item.GetString()!);
                    }
                }
            }
        }

        if (!schema.TryGetProperty("properties", out var properties) || properties.ValueKind != JsonValueKind.Object)
        {
            if (required.Count > 0)
            {
                errors.Add($"{path}: \"required\" lists properties that are not declared.");
            }

            return;
        }

        foreach (var property in properties.EnumerateObject())
        {
            if (!required.Contains(property.Name))
            {
                errors.Add($"{path}.{property.Name}: every property must be listed in \"required\" (nullable when optional).");
            }

            ValidatePropertySchema(property.Value, $"{path}.{property.Name}", errors);
        }

        foreach (var name in required.Where(name => !properties.TryGetProperty(name, out _)))
        {
            errors.Add($"{path}: \"required\" lists '{name}', which is not a declared property.");
        }
    }

    private static void ValidatePropertySchema(JsonElement schema, string path, List<string> errors)
    {
        if (schema.ValueKind != JsonValueKind.Object)
        {
            errors.Add($"{path}: a property schema must be an object.");
            return;
        }

        if (!schema.TryGetProperty("type", out var type))
        {
            errors.Add($"{path}: \"type\" is required.");
        }
        else if (type.ValueKind == JsonValueKind.String)
        {
            // A plain type is fine; objects are validated below.
        }
        else if (type.ValueKind == JsonValueKind.Array)
        {
            if (type.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.String))
            {
                errors.Add($"{path}: every entry of \"type\" must be a string.");
            }
        }
        else
        {
            errors.Add($"{path}: \"type\" must be a string or an array of strings.");
        }

        if (type.ValueKind == JsonValueKind.String && type.GetString() == "object")
        {
            ValidateObjectSchema(schema, path, errors);
        }

        if (schema.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Object)
        {
            ValidatePropertySchema(items, $"{path}[]", errors);
        }
    }
}
