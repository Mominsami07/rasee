using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Memory;
using PersonalExecutive.Domain.Memory;
using PersonalExecutive.UnitTests.Tasks;

namespace PersonalExecutive.UnitTests.Memory;

/// <summary>
/// In-memory <see cref="IMemoryRepository"/> with the same rules as the SQL one for what the tests
/// check: the case-insensitive trimmed text lookup, the count, and the list order (pinned first,
/// then newest).
/// </summary>
internal sealed class FakeMemoryRepository : IMemoryRepository
{
    public List<MemoryItem> Items { get; } = [];

    public int SaveCount { get; private set; }

    /// <summary>When set, the next save throws it (the unique index of a concurrent write).</summary>
    public Exception? SaveFailure { get; set; }

    public Task<IReadOnlyList<MemoryItem>> ListAsync(MemoryCategory? category, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MemoryItem>>(Ordered().Where(item => category == null || item.Category == category).ToArray());

    public Task<IReadOnlyList<MemoryItem>> ListAllAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MemoryItem>>(Ordered().ToArray());

    public Task<MemoryItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Items.FirstOrDefault(item => item.Id == id));

    public Task<int> CountAsync(CancellationToken cancellationToken) => Task.FromResult(Items.Count);

    public Task<bool> TextExistsAsync(string text, Guid? excludingId, CancellationToken cancellationToken)
    {
        var normalized = MemoryItem.Normalize(text);
        return Task.FromResult(Items.Any(item =>
            MemoryItem.Normalize(item.Text) == normalized && (excludingId == null || item.Id != excludingId)));
    }

    public Task AddAsync(MemoryItem item, CancellationToken cancellationToken)
    {
        Items.Add(item);
        return Task.CompletedTask;
    }

    public void Remove(MemoryItem item) => Items.Remove(item);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        if (SaveFailure is { } failure)
        {
            SaveFailure = null;
            throw failure;
        }

        return Task.CompletedTask;
    }

    private IReadOnlyList<MemoryItem> Ordered() =>
        Items
            .OrderByDescending(item => item.Pinned)
            .ThenByDescending(item => item.UpdatedAtUtc)
            .ThenByDescending(item => item.Id)
            .ToArray();
}

/// <summary>The real <see cref="MemoryService"/> over a <see cref="FakeMemoryRepository"/>.</summary>
internal static class MemoryTestSetup
{
    public static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    public static (MemoryService Service, FakeMemoryRepository Repository) Create()
    {
        var repository = new FakeMemoryRepository();
        var service = new MemoryService(
            repository,
            new FakeClock(Now, new DateOnly(2026, 12, 8)),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<MemoryService>.Instance);
        return (service, repository);
    }

    public static MemoryItem Item(
        string text,
        MemoryCategory category = MemoryCategory.Other,
        bool pinned = false,
        int updatedMinutesAgo = 0,
        MemorySource source = MemorySource.User)
    {
        var updated = Now.AddMinutes(-updatedMinutesAgo);
        return new MemoryItem
        {
            Id = Guid.NewGuid(),
            Text = text,
            Category = category,
            Source = source,
            Pinned = pinned,
            CreatedAtUtc = updated,
            UpdatedAtUtc = updated,
        };
    }
}
