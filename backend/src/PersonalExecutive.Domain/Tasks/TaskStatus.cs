namespace PersonalExecutive.Domain.Tasks;

/// <summary>
/// Lifecycle of a <see cref="TaskItem"/>. The declaration order is the logical order used for
/// sorting (Todo &lt; InProgress &lt; Done &lt; Cancelled), not an alphabetical one.
/// </summary>
public enum TaskStatus
{
    Todo = 0,
    InProgress = 1,
    Done = 2,
    Cancelled = 3,
}
