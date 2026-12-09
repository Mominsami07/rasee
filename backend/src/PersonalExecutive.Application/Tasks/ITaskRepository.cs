using PersonalExecutive.Domain.Tasks;

namespace PersonalExecutive.Application.Tasks;

/// <summary>
/// Persistence port for tasks. Implemented with EF Core in Infrastructure. A repository (instead
/// of exposing <c>IQueryable</c> or a DbContext abstraction) keeps filtering, sorting and paging
/// in the database while the Application layer stays provider-agnostic.
/// </summary>
public interface ITaskRepository
{
    /// <summary>
    /// Returns one page of tasks matching <paramref name="query"/> (with the category loaded) and
    /// the total number of matches before paging.
    /// </summary>
    Task<(IReadOnlyList<TaskItem> Items, int TotalCount)> QueryAsync(
        TaskQuery query,
        DateOnly today,
        CancellationToken cancellationToken);

    Task<TaskItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Every task of the single user (no paging, no category), for whole-list facts such as the
    /// Dashboard briefing and summary (D-014): they classify all tasks locally (overdue, due
    /// today, completed on a day in the user's zone), which a SQL filter would duplicate.
    /// </summary>
    Task<IReadOnlyList<TaskItem>> ListAllAsync(CancellationToken cancellationToken);

    Task AddAsync(TaskItem task, CancellationToken cancellationToken);

    void Remove(TaskItem task);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>Persistence port for categories, implemented with EF Core in Infrastructure.</summary>
public interface ICategoryRepository
{
    Task<IReadOnlyList<Category>> ListAsync(CancellationToken cancellationToken);

    Task<Category?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Case-insensitive name lookup, optionally excluding one category (for updates).</summary>
    Task<bool> NameExistsAsync(string name, Guid? excludingId, CancellationToken cancellationToken);

    Task AddAsync(Category category, CancellationToken cancellationToken);

    void Remove(Category category);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
