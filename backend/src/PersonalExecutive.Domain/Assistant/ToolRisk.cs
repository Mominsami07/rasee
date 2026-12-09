namespace PersonalExecutive.Domain.Assistant;

/// <summary>
/// How dangerous a tool call is, which decides whether it runs immediately or waits for the user.
/// <see cref="Read"/> tools only look at data, <see cref="Write"/> tools change internal and
/// reversible data (they run automatically and are audited), and <see cref="RequiresApproval"/>
/// tools change or delete existing data and are only executed after the user approves them in the
/// app (the model can never approve anything). External actions (mail, calendar) will always be
/// <see cref="RequiresApproval"/>. Stored as a string.
/// </summary>
public enum ToolRisk
{
    Read,
    Write,
    RequiresApproval,
}
