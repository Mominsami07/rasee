namespace PersonalExecutive.Domain.Tasks;

/// <summary>
/// A single task of the user. Status transitions are applied through <see cref="SetStatus"/> so
/// the <see cref="CompletedAtUtc"/> rule lives in one place instead of in controllers.
/// </summary>
public sealed class TaskItem
{
    public Guid Id { get; set; }

    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    public TaskStatus Status { get; set; }

    public TaskPriority Priority { get; set; }

    public DateOnly? DueDate { get; set; }

    public Guid? CategoryId { get; set; }

    public Category? Category { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }

    public DateTimeOffset? CompletedAtUtc { get; set; }

    /// <summary>
    /// Sets the status and keeps <see cref="CompletedAtUtc"/> consistent: Done records the
    /// completion time, every other status clears it.
    /// </summary>
    public void SetStatus(TaskStatus status, DateTimeOffset now)
    {
        Status = status;
        CompletedAtUtc = status == TaskStatus.Done ? now : null;
    }

    /// <summary>Stamps the update time. Called by the application layer on every update.</summary>
    public void MarkUpdated(DateTimeOffset now) => UpdatedAtUtc = now;

    /// <summary>
    /// A task is overdue when it has a due date before today (in the user's time zone) and is
    /// neither Done nor Cancelled.
    /// </summary>
    public bool IsOverdue(DateOnly today) =>
        DueDate is { } dueDate
        && dueDate < today
        && Status is not (TaskStatus.Done or TaskStatus.Cancelled);
}
