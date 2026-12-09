using Microsoft.EntityFrameworkCore;
using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Domain.Tasks;
using TaskStatus = PersonalExecutive.Domain.Tasks.TaskStatus;

namespace PersonalExecutive.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF Core implementation of <see cref="ITaskRepository"/>. Filtering, sorting and paging are
/// translated to SQL so only one page is ever loaded.
/// </summary>
public sealed class TaskRepository(AppDbContext dbContext) : ITaskRepository
{
    private const string LikeEscapeCharacter = "\\";

    public async Task<(IReadOnlyList<TaskItem> Items, int TotalCount)> QueryAsync(
        TaskQuery query,
        DateOnly today,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var tasks = dbContext.Tasks.AsNoTracking().Include(task => task.Category).AsQueryable();

        tasks = ApplyFilters(tasks, query, today);

        var totalCount = await tasks.CountAsync(cancellationToken);

        var items = await ApplySorting(tasks, query)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public Task<TaskItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Tasks
            .Include(task => task.Category)
            .FirstOrDefaultAsync(task => task.Id == id, cancellationToken);

    public async Task<IReadOnlyList<TaskItem>> ListAllAsync(CancellationToken cancellationToken) =>
        await dbContext.Tasks.AsNoTracking().ToListAsync(cancellationToken);

    public Task AddAsync(TaskItem task, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(task);
        return dbContext.Tasks.AddAsync(task, cancellationToken).AsTask();
    }

    public void Remove(TaskItem task)
    {
        ArgumentNullException.ThrowIfNull(task);
        dbContext.Tasks.Remove(task);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => dbContext.SaveChangesAsync(cancellationToken);

    /// <summary>
    /// Applies every task list filter to <paramref name="tasks"/>. <paramref name="today"/> comes
    /// from the user's time zone and decides "overdue". Public so a test can check that each
    /// filter translates to SQL without a database.
    /// </summary>
    public static IQueryable<TaskItem> ApplyFilters(IQueryable<TaskItem> tasks, TaskQuery query, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        ArgumentNullException.ThrowIfNull(query);

        if (query.Statuses.Count > 0)
        {
            tasks = tasks.Where(task => query.Statuses.Contains(task.Status));
        }

        if (query.Priorities.Count > 0)
        {
            tasks = tasks.Where(task => query.Priorities.Contains(task.Priority));
        }

        if (query.CategoryId is { } categoryId)
        {
            tasks = tasks.Where(task => task.CategoryId == categoryId);
        }

        if (query.DueFrom is { } dueFrom)
        {
            tasks = tasks.Where(task => task.DueDate >= dueFrom);
        }

        if (query.DueTo is { } dueTo)
        {
            tasks = tasks.Where(task => task.DueDate <= dueTo);
        }

        if (query.Overdue == true)
        {
            tasks = tasks.Where(task =>
                task.DueDate != null
                && task.DueDate < today
                && task.Status != TaskStatus.Done
                && task.Status != TaskStatus.Cancelled);
        }

        if (!string.IsNullOrEmpty(query.Search))
        {
            // The user's % _ and \ are escaped so they match literally (ESCAPE '\').
            var pattern = $"%{EscapeLikePattern(query.Search)}%";
            tasks = tasks.Where(task =>
                EF.Functions.ILike(task.Title, pattern, LikeEscapeCharacter)
                || (task.Description != null && EF.Functions.ILike(task.Description, pattern, LikeEscapeCharacter)));
        }

        return tasks;
    }

    /// <summary>
    /// Escapes the LIKE wildcards of user text: <c>\</c> first, then <c>%</c> and <c>_</c>.
    /// </summary>
    public static string EscapeLikePattern(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
    }

    /// <summary>
    /// Sorting with the documented logical order (enums stored as text still sort Low &lt; Medium
    /// &lt; High &lt; Urgent and Todo &lt; InProgress &lt; Done &lt; Cancelled) and stable
    /// tie-breaking on id. Due dates always put tasks without a due date last.
    /// </summary>
    public static IOrderedQueryable<TaskItem> ApplySorting(IQueryable<TaskItem> tasks, TaskQuery query)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        ArgumentNullException.ThrowIfNull(query);

        var descending = query.SortDir == SortDirection.Desc;

        return query.SortBy switch
        {
            TaskSortBy.DueDate => descending
                ? tasks.OrderBy(task => task.DueDate == null).ThenByDescending(task => task.DueDate).ThenBy(task => task.Id)
                : tasks.OrderBy(task => task.DueDate == null).ThenBy(task => task.DueDate).ThenBy(task => task.Id),
            TaskSortBy.Priority => OrderByRank(tasks, PriorityRank, descending),
            TaskSortBy.Status => OrderByRank(tasks, StatusRank, descending),
            TaskSortBy.CreatedAt => OrderByValue(tasks, task => task.CreatedAtUtc, descending),
            TaskSortBy.UpdatedAt => OrderByValue(tasks, task => task.UpdatedAtUtc, descending),
            TaskSortBy.Title => descending
                ? tasks.OrderByDescending(task => task.Title).ThenBy(task => task.Id)
                : tasks.OrderBy(task => task.Title).ThenBy(task => task.Id),
            _ => throw new ArgumentOutOfRangeException(nameof(query), query.SortBy, "Unsupported sort field."),
        };
    }

    /// <summary>Logical rank of a priority (Low 0 … Urgent 3), translated to a SQL CASE.</summary>
    internal static readonly System.Linq.Expressions.Expression<Func<TaskItem, int>> PriorityRank = task =>
        task.Priority == TaskPriority.Low ? 0
        : task.Priority == TaskPriority.Medium ? 1
        : task.Priority == TaskPriority.High ? 2
        : 3;

    /// <summary>Logical rank of a status (Todo 0 … Cancelled 3), translated to a SQL CASE.</summary>
    internal static readonly System.Linq.Expressions.Expression<Func<TaskItem, int>> StatusRank = task =>
        task.Status == TaskStatus.Todo ? 0
        : task.Status == TaskStatus.InProgress ? 1
        : task.Status == TaskStatus.Done ? 2
        : 3;

    private static IOrderedQueryable<TaskItem> OrderByRank(
        IQueryable<TaskItem> tasks,
        System.Linq.Expressions.Expression<Func<TaskItem, int>> rank,
        bool descending) =>
        descending
            ? tasks.OrderByDescending(rank).ThenBy(task => task.Id)
            : tasks.OrderBy(rank).ThenBy(task => task.Id);

    private static IOrderedQueryable<TaskItem> OrderByValue<T>(
        IQueryable<TaskItem> tasks,
        System.Linq.Expressions.Expression<Func<TaskItem, T>> selector,
        bool descending) =>
        descending
            ? tasks.OrderByDescending(selector).ThenBy(task => task.Id)
            : tasks.OrderBy(selector).ThenBy(task => task.Id);
}
