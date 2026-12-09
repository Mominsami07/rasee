namespace PersonalExecutive.Domain.Assistant;

/// <summary>
/// Author of a stored message. System prompts are built per request and never stored, so only
/// these three roles exist in the database. Stored as strings (readable in the database).
/// </summary>
public enum ConversationRole
{
    User,
    Assistant,
    Tool,
}
