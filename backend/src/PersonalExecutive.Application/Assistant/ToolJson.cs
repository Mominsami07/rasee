using System.Text.Json;
using PersonalExecutive.Domain.Assistant;

namespace PersonalExecutive.Application.Assistant;

/// <summary>
/// The JSON exchanged around tool calls, in one place (the database columns are <c>jsonb</c>):
/// the stored call arguments, the sanitized action result/errors, and the tool message sent back
/// to the model as <c>{ "status": "succeeded"|"pending_approval"|"failed", "actionId", "data"?,
/// "errors"?, "message" }</c>.
/// </summary>
public static class ToolJson
{
    public const string Succeeded = "succeeded";
    public const string PendingApproval = "pending_approval";
    public const string Failed = "failed";

    public const string PendingApprovalMessage = "Not done yet: waiting for the user's approval.";

    /// <summary>The fixed text the model gets instead of an exception message.</summary>
    public const string InternalErrorMessage = "An internal error occurred.";

    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    /// <summary>The status word the model sees for an outcome.</summary>
    public static string StatusWord(ToolOutcome outcome) => outcome switch
    {
        ToolOutcome.Succeeded => Succeeded,
        ToolOutcome.PendingApproval => PendingApproval,
        _ => Failed,
    };

    /// <summary>The status word of a stored action.</summary>
    public static string StatusWord(AssistantActionStatus status) => status switch
    {
        AssistantActionStatus.Executed or AssistantActionStatus.ApprovedExecuted => Succeeded,
        AssistantActionStatus.PendingApproval => PendingApproval,
        _ => Failed,
    };

    /// <summary>
    /// The tool message text of one action: the structured result, always with the action id so the
    /// model (and the user) can refer to it. Built from the action's sanitized result, never from
    /// an exception.
    /// </summary>
    public static string BuildToolMessage(AssistantAction action)
    {
        ArgumentNullException.ThrowIfNull(action);

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("status", StatusWord(action.Status));
            writer.WriteString("actionId", action.Id);

            if (action.Result is not null && TryParseObject(action.Result) is { } result)
            {
                using (result)
                {
                    if (result.RootElement.TryGetProperty("data", out var data))
                    {
                        writer.WritePropertyName("data");
                        data.WriteTo(writer);
                    }
                }
            }

            if (action.Errors is not null && TryParseObject(action.Errors) is { } errors)
            {
                using (errors)
                {
                    writer.WritePropertyName("errors");
                    errors.RootElement.WriteTo(writer);
                }
            }

            writer.WriteString("message", action.Status == AssistantActionStatus.PendingApproval
                ? PendingApprovalMessage
                : MessageOf(action));
            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>The short message of an action (its stored result message, or a fixed default).</summary>
    public static string MessageOf(AssistantAction action)
    {
        if (action.Result is not null && TryParseObject(action.Result) is { } result)
        {
            using (result)
            {
                if (result.RootElement.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String)
                {
                    return message.GetString()!;
                }
            }
        }

        return action.Status switch
        {
            AssistantActionStatus.PendingApproval => PendingApprovalMessage,
            AssistantActionStatus.Rejected => "Rejected by the user; nothing was done.",
            AssistantActionStatus.ApprovedExecuted => "Approved and executed.",
            AssistantActionStatus.ApprovalFailed => InternalErrorMessage,
            AssistantActionStatus.Executed => "Executed.",
            _ => InternalErrorMessage,
        };
    }

    /// <summary>Serializes a tool result for storage (sanitized: its message is already safe).</summary>
    public static string SerializeResult(Guid actionId, ToolResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("status", StatusWord(result.Outcome));
            writer.WriteString("actionId", actionId);
            if (result.Data is { } data)
            {
                writer.WritePropertyName("data");
                data.WriteTo(writer);
            }

            if (result.Errors is { Count: > 0 } errors)
            {
                writer.WritePropertyName("errors");
                JsonSerializer.Serialize(writer, errors, SerializerOptions);
            }

            writer.WriteString("message", result.Message);
            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>The errors object of a result as JSON (null when there are none).</summary>
    public static string? SerializeErrors(IReadOnlyDictionary<string, string[]>? errors) =>
        errors is { Count: > 0 } ? JsonSerializer.Serialize(errors, SerializerOptions) : null;

    /// <summary>Every message of an errors object, flattened ("title: Title is required.").</summary>
    public static IReadOnlyList<string> FlattenErrors(IReadOnlyDictionary<string, string[]>? errors) =>
        errors is null
            ? []
            : errors.SelectMany(pair => pair.Value.Select(message => $"{pair.Key}: {message}")).ToArray();

    /// <summary>The arguments JSON of a call, stored as an object when it parses (jsonb column).</summary>
    public static string NormalizeArguments(string? argumentsJson)
    {
        if (string.IsNullOrWhiteSpace(argumentsJson))
        {
            return "{}";
        }

        try
        {
            using var document = JsonDocument.Parse(argumentsJson);
            return document.RootElement.GetRawText();
        }
        catch (JsonException)
        {
            // Invalid JSON is stored as text (quoted) so the row keeps what the model sent.
            return JsonSerializer.Serialize(argumentsJson, SerializerOptions);
        }
    }

    private static JsonDocument? TryParseObject(string json)
    {
        try
        {
            var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                return document;
            }

            document.Dispose();
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
