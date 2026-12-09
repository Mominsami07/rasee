using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Domain.Tasks;

namespace PersonalExecutive.UnitTests.Tasks;

/// <summary>In-memory <see cref="ITaskRepository"/> for service rule tests.</summary>
internal sealed class FakeTaskRepository : ITaskRepository
{
    public List<TaskItem> Items { get; } = [];

    public int SaveCount { get; private set; }

    public Task<(IReadOnlyList<TaskItem> Items, int TotalCount)> QueryAsync(TaskQuery query, DateOnly today, CancellationToken cancellationToken) =>
        Task.FromResult(((IReadOnlyList<TaskItem>)Items, Items.Count));

    public Task<TaskItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Items.FirstOrDefault(item => item.Id == id));

    public Task<IReadOnlyList<TaskItem>> ListAllAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TaskItem>>(Items.ToArray());

    public Task AddAsync(TaskItem task, CancellationToken cancellationToken)
    {
        Items.Add(task);
        return Task.CompletedTask;
    }

    public void Remove(TaskItem task) => Items.Remove(task);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.CompletedTask;
    }
}

/// <summary>In-memory <see cref="ICategoryRepository"/> for service tests.</summary>
internal sealed class FakeCategoryRepository : ICategoryRepository
{
    public List<Category> Items { get; } = [];

    public Task<IReadOnlyList<Category>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Category>>(Items.OrderBy(category => category.Name).ToArray());

    public Task<Category?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Items.FirstOrDefault(category => category.Id == id));

    public Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Items.Any(category => category.Id == id));

    public Task<bool> NameExistsAsync(string name, Guid? excludingId, CancellationToken cancellationToken) =>
        Task.FromResult(Items.Any(category =>
            string.Equals(category.Name, name, StringComparison.OrdinalIgnoreCase) && category.Id != excludingId));

    public Task AddAsync(Category category, CancellationToken cancellationToken)
    {
        Items.Add(category);
        return Task.CompletedTask;
    }

    public void Remove(Category category) => Items.Remove(category);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
