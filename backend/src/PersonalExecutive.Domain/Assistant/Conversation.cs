namespace PersonalExecutive.Domain.Assistant;

/// <summary>
/// One chat conversation of the single user. <see cref="Title"/> is null until it is known: the
/// first user message (trimmed) names it, unless the user gave a title when creating it.
/// <see cref="UpdatedAtUtc"/> orders the conversation list.
/// </summary>
public sealed class Conversation
{
    public Guid Id { get; set; }

    public string? Title { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }

    public List<ConversationMessage> Messages { get; set; } = [];

    /// <summary>Every tool call made in this conversation, with its outcome.</summary>
    public List<AssistantAction> Actions { get; set; } = [];

    /// <summary>The next 1-based sequence number of this conversation.</summary>
    public int NextSequence() => Messages.Count == 0 ? 1 : Messages.Max(message => message.Sequence) + 1;

    /// <summary>Stamps a change (new message, rename) so the list can show the most recent first.</summary>
    public void Touch(DateTimeOffset now) => UpdatedAtUtc = now;
}
