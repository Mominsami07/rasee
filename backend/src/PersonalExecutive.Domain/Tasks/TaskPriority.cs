namespace PersonalExecutive.Domain.Tasks;

/// <summary>
/// Priority of a <see cref="TaskItem"/>. The declaration order is the logical order used for
/// sorting (Low &lt; Medium &lt; High &lt; Urgent), not an alphabetical one.
/// </summary>
public enum TaskPriority
{
    Low = 0,
    Medium = 1,
    High = 2,
    Urgent = 3,
}
