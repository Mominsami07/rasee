using PersonalExecutive.Domain.Tasks;
using TaskStatus = PersonalExecutive.Domain.Tasks.TaskStatus;

namespace PersonalExecutive.Application.Tasks;

// Request and response DTOs. They are deliberately separate from the domain entities so the API
// contract can change without touching the domain model (and vice versa).

/// <summary>
/// Body of <c>POST /api/tasks</c>. Enum-like values are plain strings so an unknown value becomes
/// a field error from the validator instead of a JSON converter failure.
/// </summary>
public sealed class CreateTaskRequest
{
    public string? Title { get; init; }

    public string? Description { get; init; }

    public string? Status { get; init; }

    public string? Priority { get; init; }

    public string? DueDate { get; init; }

    public Guid? CategoryId { get; init; }
}

/// <summary>Body of <c>PUT /api/tasks/{id}</c>: every editable field, latest value wins.</summary>
public sealed class UpdateTaskRequest
{
    public string? Title { get; init; }

    public string? Description { get; init; }

    public string? Status { get; init; }

    public string? Priority { get; init; }

    public string? DueDate { get; init; }

    public Guid? CategoryId { get; init; }
}

/// <summary>Body of <c>PATCH /api/tasks/{id}/status</c>.</summary>
public sealed class ChangeTaskStatusRequest
{
    public string? Status { get; init; }
}

/// <summary>Body of <c>POST /api/categories</c> and <c>PUT /api/categories/{id}</c>.</summary>
public sealed class CategoryRequest
{
    public string? Name { get; init; }

    public string? Color { get; init; }
}

/// <summary>Raw query string of <c>GET /api/tasks</c>; parsed and validated by <see cref="TaskQueryValidator"/>.</summary>
public sealed record TaskQueryRequest(
    string? Status,
    string? Priority,
    string? CategoryId,
    string? DueFrom,
    string? DueTo,
    string? Overdue,
    string? Search,
    string? SortBy,
    string? SortDir,
    string? Page,
    string? PageSize);

/// <summary>A task as returned by the API. <see cref="DueDate"/> is <c>yyyy-MM-dd</c> or null.</summary>
public sealed record TaskResponse(
    Guid Id,
    string Title,
    string? Description,
    TaskStatus Status,
    TaskPriority Priority,
    DateOnly? DueDate,
    Guid? CategoryId,
    string? CategoryName,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    bool IsOverdue);

/// <summary>One page of tasks. <c>{ items, page, pageSize, totalCount }</c>.</summary>
public sealed record TaskPageResponse(IReadOnlyList<TaskResponse> Items, int Page, int PageSize, int TotalCount);

/// <summary>A category as returned by the API.</summary>
public sealed record CategoryResponse(Guid Id, string Name, string? Color, DateTimeOffset CreatedAtUtc);
