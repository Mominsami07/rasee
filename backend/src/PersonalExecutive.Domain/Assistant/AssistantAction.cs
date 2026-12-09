namespace PersonalExecutive.Domain.Assistant;

/// <summary>
/// One tool call of the model, recorded independently of the assistant's text: the tool name, the
/// arguments it was called with, its risk, its <see cref="AssistantActionStatus"/> and the
/// sanitized result. The UI renders action cards from these rows, and the truth about what happened
/// comes from here, never from model text.
/// <para>
/// <see cref="MessageId"/> is the assistant message that carried the call and
/// <see cref="ToolCallId"/> the provider's call id (the tool message answers it). For an approval
/// tool <see cref="Arguments"/> holds the validated arguments: approving executes exactly these, never
/// arguments sent by a client.
/// </para>
/// </summary>
public sealed class AssistantAction
{
    public Guid Id { get; set; }

    public Guid ConversationId { get; set; }

    public Conversation? Conversation { get; set; }

    /// <summary>The assistant message whose <c>tool_calls</c> contains this call.</summary>
    public Guid MessageId { get; set; }

    /// <summary>The provider call id (paired with the tool message).</summary>
    public string ToolCallId { get; set; } = string.Empty;

    public string ToolName { get; set; } = string.Empty;

    /// <summary>The raw arguments JSON string of the call, or the stored object for approval tools.</summary>
    public string? Arguments { get; set; }

    public ToolRisk Risk { get; set; }

    public AssistantActionStatus Status { get; set; }

    /// <summary>The sanitized result as JSON (<c>{ status, actionId, data?, errors?, message }</c>), or null.</summary>
    public string? Result { get; set; }

    /// <summary>Field errors as JSON (<c>{ field: [messages] }</c>) when the call failed validation, or null.</summary>
    public string? Errors { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>When the user approved or rejected it; null while the action was never decided.</summary>
    public DateTimeOffset? DecidedAtUtc { get; set; }

    /// <summary>True once the user decided (approved or rejected): the action can no longer change.</summary>
    public bool IsDecided => Status is AssistantActionStatus.ApprovedExecuted
        or AssistantActionStatus.ApprovalFailed
        or AssistantActionStatus.Rejected;
}
