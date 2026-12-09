using System.Text;
using System.Text.Json;

namespace PersonalExecutive.Application.Assistant;

/// <summary>
/// Builds strict-mode JSON schemas for tools (<c>docs/SUBQ_API.md</c>) with a small fluent API, so a
/// tool declares its fields once and cannot forget <c>required</c>,
/// <c>additionalProperties: false</c> or the nullable type of an optional field.
/// </summary>
public sealed class ToolSchema
{
    private readonly List<Property> _properties = [];

    private ToolSchema()
    {
    }

    public static ToolSchema Object() => new();

    /// <summary>A required string field with a short description for the model.</summary>
    public ToolSchema RequiredString(string name, string description) =>
        Add(name, ["string"], description);

    /// <summary>
    /// An optional field: a nullable type that is still required in strict mode
    /// (<c>"type": ["string","null"]</c>), so the model sends an explicit null when it means "unset".
    /// </summary>
    public ToolSchema OptionalString(string name, string description) =>
        Add(name, ["string", "null"], description);

    public ToolSchema OptionalBool(string name, string description) =>
        Add(name, ["boolean", "null"], description);

    /// <summary>The schema as a JSON string (property order follows the declaration order).</summary>
    public string ToJson()
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("type", "object");

            writer.WriteStartObject("properties");
            foreach (var property in _properties)
            {
                writer.WritePropertyName(property.Name);
                writer.WriteStartObject();
                writer.WriteStartArray("type");
                foreach (var type in property.Types)
                {
                    writer.WriteStringValue(type);
                }

                writer.WriteEndArray();
                writer.WriteString("description", property.Description);
                writer.WriteEndObject();
            }

            writer.WriteEndObject();

            // Strict mode: every property is required, optional ones as nullable types.
            writer.WriteStartArray("required");
            foreach (var property in _properties)
            {
                writer.WriteStringValue(property.Name);
            }

            writer.WriteEndArray();
            writer.WriteBoolean("additionalProperties", false);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private ToolSchema Add(string name, string[] types, string description)
    {
        _properties.Add(new Property(name, types, description));
        return this;
    }

    private sealed record Property(string Name, string[] Types, string Description);
}
