namespace PersonalExecutive.Domain.Tasks;

/// <summary>
/// A user-defined grouping for tasks. Names are unique case-insensitively; the color is an
/// optional hex value (<c>#RRGGBB</c>).
/// </summary>
public sealed class Category
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Color { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public ICollection<TaskItem> Tasks { get; } = [];
}
