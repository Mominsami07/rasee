using System.Text.Json;

namespace PersonalExecutive.Application.Assistant;

/// <summary>
/// Checks one tool call's arguments against the tool's JSON schema (the strict subset we generate:
/// object types with properties, required, additionalProperties false, arrays of primitives and
/// nullable types). Model output is untrusted, so a wrong type or a missing property is a field
/// error (all of them collected), never an exception. Semantic rules are not checked here: the
/// tool's own validators do that.
/// </summary>
public static class ToolArgumentValidator
{
    /// <summary>Every schema violation as <c>field -> messages</c> (empty when the arguments match).</summary>
    public static IReadOnlyDictionary<string, string[]> Validate(JsonElement arguments, string parametersJson)
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        JsonDocument schema;
        try
        {
            schema = JsonDocument.Parse(parametersJson);
        }
        catch (JsonException)
        {
            // A registry schema is valid by construction (ToolRegistry checks it); this only guards a bug.
            errors["arguments"] = ["The tool schema is invalid."];
            return ToDictionary(errors);
        }

        using (schema)
        {
            ValidateValue(arguments, schema.RootElement, parent: null, errors);
        }

        return ToDictionary(errors);
    }

    private static void ValidateValue(
        JsonElement value,
        JsonElement schema,
        string? parent,
        Dictionary<string, List<string>> errors)
    {
        if (!schema.TryGetProperty("type", out var typeElement))
        {
            return;
        }

        var allowedTypes = typeElement.ValueKind == JsonValueKind.Array
            ? typeElement.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString()!).ToArray()
            : [typeElement.GetString()!];

        if (!MatchesAnyType(value, allowedTypes))
        {
            Add(errors, parent ?? "arguments", ExpectedMessage(allowedTypes));
            return;
        }

        if (value.ValueKind == JsonValueKind.Object && schema.TryGetProperty("properties", out var properties))
        {
            foreach (var property in properties.EnumerateObject())
            {
                var path = parent is null ? property.Name : $"{parent}.{property.Name}";
                if (value.TryGetProperty(property.Name, out var propertyValue))
                {
                    ValidateValue(propertyValue, property.Value, path, errors);
                }
            }

            if (schema.TryGetProperty("required", out var required) && required.ValueKind == JsonValueKind.Array)
            {
                foreach (var name in required.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String))
                {
                    if (!value.TryGetProperty(name.GetString()!, out _))
                    {
                        Add(errors, parent is null ? name.GetString()! : $"{parent}.{name.GetString()}", "Is required.");
                    }
                }
            }

            if (schema.TryGetProperty("additionalProperties", out var additional) && additional.ValueKind == JsonValueKind.False)
            {
                foreach (var actual in value.EnumerateObject())
                {
                    if (!properties.TryGetProperty(actual.Name, out _))
                    {
                        Add(errors, parent is null ? actual.Name : $"{parent}.{actual.Name}", "Is not an allowed argument.");
                    }
                }
            }
        }

        if (value.ValueKind == JsonValueKind.Array && schema.TryGetProperty("items", out var items))
        {
            var index = 0;
            foreach (var item in value.EnumerateArray())
            {
                ValidateValue(item, items, parent is null ? $"[{index}]" : $"{parent}[{index}]", errors);
                index++;
            }
        }
    }

    private static bool MatchesAnyType(JsonElement value, string[] allowedTypes) =>
        allowedTypes.Any(type => type switch
        {
            "string" => value.ValueKind == JsonValueKind.String,
            "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "number" => value.ValueKind == JsonValueKind.Number,
            "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out _),
            "object" => value.ValueKind == JsonValueKind.Object,
            "array" => value.ValueKind == JsonValueKind.Array,
            "null" => value.ValueKind == JsonValueKind.Null,
            _ => false,
        });

    private static string ExpectedMessage(string[] allowedTypes)
    {
        var names = allowedTypes.Select(type => type switch
        {
            "null" => "null",
            "boolean" => "true or false",
            "integer" => "a whole number",
            "number" => "a number",
            "object" => "an object",
            "array" => "an array",
            _ => $"a {type}",
        }).ToArray();

        return allowedTypes.Length == 1
            ? $"Must be {names[0]}."
            : $"Must be {string.Join(", ", names[..^1])} or {names[^1]}.";
    }

    private static void Add(Dictionary<string, List<string>> errors, string field, string message)
    {
        if (!errors.TryGetValue(field, out var messages))
        {
            messages = [];
            errors[field] = messages;
        }

        messages.Add(message);
    }

    private static IReadOnlyDictionary<string, string[]> ToDictionary(Dictionary<string, List<string>> errors) =>
        errors.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray(), StringComparer.Ordinal);
}
