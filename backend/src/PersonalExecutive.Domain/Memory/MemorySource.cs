namespace PersonalExecutive.Domain.Memory;

/// <summary>
/// Where a saved note came from: the user typed it (<see cref="User"/>) or the assistant proposed it
/// and the user approved it (<see cref="Assistant"/>). Stored as its camelCase wire name.
/// </summary>
public enum MemorySource
{
    User,
    Assistant,
}
