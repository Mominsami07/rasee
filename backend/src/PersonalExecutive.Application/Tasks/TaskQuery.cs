using PersonalExecutive.Domain.Tasks;
using TaskStatus = PersonalExecutive.Domain.Tasks.TaskStatus;

namespace PersonalExecutive.Application.Tasks;

/// <summary>Sort keys accepted by <c>GET /api/tasks?sortBy=</c> (wire names are camelCase).</summary>
public enum TaskSortBy
{
    DueDate,
    Priority,
    Status,
    CreatedAt,
    UpdatedAt,
    Title,
}

public enum SortDirection
{
    Asc,
    Desc,
}

/// <summary>
/// A validated task list query. The repository applies filters, sorting and paging in the
/// database; <see cref="Today"/> comes from <see cref="Common.IClock"/> and decides "overdue".
/// </summary>
public sealed record TaskQuery
{
    public const int DefaultPageSize = 20;

    public IReadOnlyList<TaskStatus> Statuses { get; init; } = [];

    public IReadOnlyList<TaskPriority> Priorities { get; init; } = [];

    public Guid? CategoryId { get; init; }

    public DateOnly? DueFrom { get; init; }

    public DateOnly? DueTo { get; init; }

    /// <summary>When true: due date before today and status neither Done nor Cancelled.</summary>
    public bool? Overdue { get; init; }

    public string? Search { get; init; }

    public TaskSortBy SortBy { get; init; } = TaskSortBy.DueDate;

    public SortDirection SortDir { get; init; } = SortDirection.Asc;

    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = DefaultPageSize;
}
