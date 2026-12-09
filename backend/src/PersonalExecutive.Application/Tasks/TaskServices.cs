using PersonalExecutive.Application.Common;
using PersonalExecutive.Domain.Tasks;

namespace PersonalExecutive.Application.Tasks;

/// <summary>Use cases for tasks. Rules (status/completion, timestamps) live in the domain and here, never in controllers.</summary>
public interface ITaskService
{
    Task<TaskPageResponse> ListAsync(TaskQueryRequest request, CancellationToken cancellationToken);

    Task<TaskResponse?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary><paramref name="bindingErrors"/> are JSON type errors from the body; they are reported with the semantic ones.</summary>
    Task<TaskResponse> CreateAsync(
        CreateTaskRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null);

    Task<TaskResponse?> UpdateAsync(
        Guid id,
        UpdateTaskRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null);

    Task<TaskResponse?> ChangeStatusAsync(
        Guid id,
        ChangeTaskStatusRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null);

    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken);
}

public sealed class TaskService(
    ITaskRepository tasks,
    ICategoryRepository categories,
    IClock clock) : ITaskService
{
    public async Task<TaskPageResponse> ListAsync(TaskQueryRequest request, CancellationToken cancellationToken)
    {
        var query = TaskQueryValidator.Validate(request);
        var today = clock.Today;

        var (items, totalCount) = await tasks.QueryAsync(query, today, cancellationToken);

        return new TaskPageResponse(
            items.Select(task => ToResponse(task, today)).ToArray(),
            query.Page,
            query.PageSize,
            totalCount);
    }

    public async Task<TaskResponse?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var task = await tasks.GetByIdAsync(id, cancellationToken);
        return task is null ? null : ToResponse(task, clock.Today);
    }

    public async Task<TaskResponse> CreateAsync(
        CreateTaskRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        var categoryExists = request.CategoryId is null || await categories.ExistsAsync(request.CategoryId.Value, cancellationToken);
        var input = TaskValidators.ValidateTaskInput(
            request.Title, request.Description, request.Status, request.Priority, request.DueDate, request.CategoryId, categoryExists, bindingErrors);

        var now = clock.UtcNow;
        var task = new TaskItem
        {
            Id = Guid.NewGuid(),
            Title = input.Title,
            Description = input.Description,
            Priority = input.Priority,
            DueDate = input.DueDate,
            CategoryId = input.CategoryId,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
        task.SetStatus(input.Status, now);

        await tasks.AddAsync(task, cancellationToken);
        await tasks.SaveChangesAsync(cancellationToken);

        // Reload so the response carries the category name the request asked for.
        return ToResponse(await tasks.GetByIdAsync(task.Id, cancellationToken) ?? task, clock.Today);
    }

    public async Task<TaskResponse?> UpdateAsync(
        Guid id,
        UpdateTaskRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        var task = await tasks.GetByIdAsync(id, cancellationToken);
        if (task is null)
        {
            return null;
        }

        var categoryExists = request.CategoryId is null || await categories.ExistsAsync(request.CategoryId.Value, cancellationToken);
        var input = TaskValidators.ValidateTaskInput(
            request.Title, request.Description, request.Status, request.Priority, request.DueDate, request.CategoryId, categoryExists, bindingErrors);

        var now = clock.UtcNow;
        task.Title = input.Title;
        task.Description = input.Description;
        task.Priority = input.Priority;
        task.DueDate = input.DueDate;
        task.CategoryId = input.CategoryId;
        task.SetStatus(input.Status, now);
        task.MarkUpdated(now);

        await tasks.SaveChangesAsync(cancellationToken);

        return ToResponse(await tasks.GetByIdAsync(id, cancellationToken) ?? task, clock.Today);
    }

    public async Task<TaskResponse?> ChangeStatusAsync(
        Guid id,
        ChangeTaskStatusRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        var status = TaskValidators.ValidateStatusChange(request.Status, bindingErrors);

        var task = await tasks.GetByIdAsync(id, cancellationToken);
        if (task is null)
        {
            return null;
        }

        var now = clock.UtcNow;
        task.SetStatus(status, now);
        task.MarkUpdated(now);
        await tasks.SaveChangesAsync(cancellationToken);

        return ToResponse(task, clock.Today);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var task = await tasks.GetByIdAsync(id, cancellationToken);
        if (task is null)
        {
            return false;
        }

        tasks.Remove(task);
        await tasks.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static TaskResponse ToResponse(TaskItem task, DateOnly today) =>
        new(
            task.Id,
            task.Title,
            task.Description,
            task.Status,
            task.Priority,
            task.DueDate,
            task.CategoryId,
            task.Category?.Name,
            task.CreatedAtUtc,
            task.UpdatedAtUtc,
            task.CompletedAtUtc,
            task.IsOverdue(today));
}

/// <summary>Use cases for categories.</summary>
public interface ICategoryService
{
    Task<IReadOnlyList<CategoryResponse>> ListAsync(CancellationToken cancellationToken);

    Task<CategoryResponse> CreateAsync(
        CategoryRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null);

    Task<CategoryResponse?> UpdateAsync(
        Guid id,
        CategoryRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null);

    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken);
}

public sealed class CategoryService(ICategoryRepository categories, IClock clock) : ICategoryService
{
    public async Task<IReadOnlyList<CategoryResponse>> ListAsync(CancellationToken cancellationToken) =>
        (await categories.ListAsync(cancellationToken)).Select(ToResponse).ToArray();

    public async Task<CategoryResponse> CreateAsync(
        CategoryRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        var input = TaskValidators.ValidateCategoryInput(request.Name, request.Color, bindingErrors);
        await EnsureNameIsUniqueAsync(input.Name, excludingId: null, cancellationToken);

        var category = new Category
        {
            Id = Guid.NewGuid(),
            Name = input.Name,
            Color = input.Color,
            CreatedAtUtc = clock.UtcNow,
        };

        await categories.AddAsync(category, cancellationToken);
        await SaveAsync(cancellationToken);

        return ToResponse(category);
    }

    public async Task<CategoryResponse?> UpdateAsync(
        Guid id,
        CategoryRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        var category = await categories.GetByIdAsync(id, cancellationToken);
        if (category is null)
        {
            return null;
        }

        var input = TaskValidators.ValidateCategoryInput(request.Name, request.Color, bindingErrors);
        await EnsureNameIsUniqueAsync(input.Name, excludingId: id, cancellationToken);

        category.Name = input.Name;
        category.Color = input.Color;
        await SaveAsync(cancellationToken);

        return ToResponse(category);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var category = await categories.GetByIdAsync(id, cancellationToken);
        if (category is null)
        {
            return false;
        }

        // The FK is ON DELETE SET NULL: the database uncategorizes the category's tasks.
        categories.Remove(category);
        await categories.SaveChangesAsync(cancellationToken);
        return true;
    }

    private async Task EnsureNameIsUniqueAsync(string name, Guid? excludingId, CancellationToken cancellationToken)
    {
        if (await categories.NameExistsAsync(name, excludingId, cancellationToken))
        {
            throw new ValidationException(
                new Dictionary<string, string[]> { [FieldNames.Name] = ["A category with this name already exists."] });
        }
    }

    /// <summary>
    /// The unique index on lower(name) is the last line of defence (two concurrent requests); a
    /// violation is reported as a field error on name instead of a 500.
    /// </summary>
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await categories.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            throw new ValidationException(
                new Dictionary<string, string[]> { [FieldNames.Name] = ["A category with this name already exists."] });
        }
    }

    private static CategoryResponse ToResponse(Category category) =>
        new(category.Id, category.Name, category.Color, category.CreatedAtUtc);
}
