using System.Text.Json;
using PersonalExecutive.Domain.Assistant;

namespace PersonalExecutive.Application.Assistant;

/// <summary>
/// JSON of the stored tool-call column: <c>[{ "id", "name", "arguments" }]</c> for an assistant
/// message. It is the only JSON the Application layer reads or writes on messages, so the format
/// lives in one place (the database column is <c>jsonb</c>).
/// </summary>
public static class MessageJson
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private sealed record StoredToolCall(string Id, string Name, string Arguments);

    /// <summary>Serializes tool calls for storage; null when there are none.</summary>
    public static string? SerializeToolCalls(IReadOnlyList<AiToolCall>? toolCalls)
    {
        if (toolCalls is null || toolCalls.Count == 0)
        {
            return null;
        }

        return JsonSerializer.Serialize(
            toolCalls.Select(call => new StoredToolCall(call.Id, call.Name, call.ArgumentsJson)).ToArray(),
            SerializerOptions);
    }

    /// <summary>Reads the stored tool calls; null when the column is empty or unreadable.</summary>
    public static IReadOnlyList<AiToolCall>? DeserializeToolCalls(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            var stored = JsonSerializer.Deserialize<StoredToolCall[]>(json, SerializerOptions);
            return stored is null or { Length: 0 }
                ? null
                : stored.Select(call => new AiToolCall(call.Id, call.Name, call.Arguments)).ToArray();
        }
        catch (JsonException)
        {
            // A row written by an older format must not break a conversation read.
            return null;
        }
    }

    /// <summary>The tool calls of a stored message as API DTOs (empty when there are none).</summary>
    public static IReadOnlyList<ToolCallDto>? ToDtos(string? json) =>
        DeserializeToolCalls(json)?.Select(call => new ToolCallDto(call.Id, call.Name, call.ArgumentsJson)).ToArray();
}
