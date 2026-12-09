using PersonalExecutive.Domain.Assistant;

namespace PersonalExecutive.Application.Assistant;

// Request and response DTOs of the assistant API (camelCase on the wire).

/// <summary>Body of <c>POST /api/assistant/conversations</c>; the whole body is optional.</summary>
public sealed class CreateConversationRequest
{
    public string? Title { get; init; }
}

/// <summary>Body of <c>POST /api/assistant/conversations/{id}/messages</c>.</summary>
public sealed class SendMessageRequest
{
    public string? Content { get; init; }
}

/// <summary>One tool call of a stored assistant message (kept so history rebuilds as valid pairs).</summary>
public sealed record ToolCallDto(string Id, string Name, string ArgumentsJson);

/// <summary>
/// A stored message as returned by the API. <see cref="ToolCalls"/> is only set on assistant
/// messages and <see cref="ToolCallId"/> only on tool messages; both are marked as such.
/// </summary>
public sealed record MessageResponse(
    Guid Id,
    int Sequence,
    ConversationRole Role,
    string? Content,
    IReadOnlyList<ToolCallDto>? ToolCalls,
    string? ToolCallId,
    DateTimeOffset CreatedAtUtc);

/// <summary>An item of the conversation list: the title and when it last changed.</summary>
public sealed record ConversationSummaryResponse(Guid Id, string Title, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc);

/// <summary>A conversation with its messages in order and its tool actions (newest first).</summary>
public sealed record ConversationResponse(
    Guid Id,
    string Title,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    IReadOnlyList<MessageResponse> Messages,
    IReadOnlyList<AssistantActionResponse> Actions);

/// <summary>
/// Everything one turn stored: the user message, the final assistant text, every new message of
/// the assistant (tool calls, tool results and the final text) and the actions created by the tool
/// calls. The assistant never claims more than these records show.
/// </summary>
public sealed record SendMessageResponse(
    MessageResponse UserMessage,
    MessageResponse AssistantMessage,
    IReadOnlyList<MessageResponse> AssistantMessages,
    IReadOnlyList<AssistantActionResponse> Actions);
