using System.Text.Json;
using PersonalExecutive.Domain.Assistant;

namespace PersonalExecutive.Application.Assistant;

/// <summary>
/// One recorded tool call as returned by the API (the action card data): what was called, with
/// which arguments, its risk, its status, the sanitized result and when the user decided it.
/// <see cref="Arguments"/> and <see cref="Result"/> are JSON elements (the stored <c>jsonb</c>).
/// </summary>
public sealed record AssistantActionResponse(
    Guid Id,
    Guid ConversationId,
    Guid MessageId,
    string ToolCallId,
    string ToolName,
    JsonElement? Arguments,
    ToolRisk Risk,
    AssistantActionStatus Status,
    JsonElement? Result,
    JsonElement? Errors,
    string? Description,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? DecidedAtUtc);

/// <summary>Maps stored actions to the API shape.</summary>
public static class AssistantActionMapping
{
    public static AssistantActionResponse ToResponse(AssistantAction action)
    {
        ArgumentNullException.ThrowIfNull(action);

        return new AssistantActionResponse(
            action.Id,
            action.ConversationId,
            action.MessageId,
            action.ToolCallId,
            action.ToolName,
            Parse(action.Arguments),
            action.Risk,
            action.Status,
            Parse(action.Result),
            Parse(action.Errors),
            action.Status == AssistantActionStatus.PendingApproval ? ToolJson.MessageOf(action) : null,
            action.CreatedAtUtc,
            action.DecidedAtUtc);
    }

    /// <summary>Stored JSON text as a detached element; unreadable text becomes a JSON string.</summary>
    private static JsonElement? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            using var document = JsonDocument.Parse(JsonSerializer.Serialize(json));
            return document.RootElement.Clone();
        }
    }
}
