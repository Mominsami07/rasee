namespace PersonalExecutive.Domain.Assistant;

/// <summary>
/// One stored message of a conversation. <see cref="Sequence"/> keeps the order (a unique index on
/// conversation + sequence enforces it). An assistant message may carry <see cref="ToolCalls"/>
/// (JSON) and a tool message carries the <see cref="ToolCallId"/> it answers, so the history always
/// rebuilds as valid assistant/tool pairs. Reasoning text is never stored.
/// </summary>
public sealed class ConversationMessage
{
    public Guid Id { get; set; }

    public Guid ConversationId { get; set; }

    public Conversation? Conversation { get; set; }

    public int Sequence { get; set; }

    public ConversationRole Role { get; set; }

    public string? Content { get; set; }

    /// <summary>Assistant tool calls as JSON (<c>[{ id, name, argumentsJson }]</c>), or null.</summary>
    public string? ToolCalls { get; set; }

    /// <summary>For a tool message: the id of the assistant tool call it answers.</summary>
    public string? ToolCallId { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
}
