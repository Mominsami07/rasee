using PersonalExecutive.Domain.Memory;

namespace PersonalExecutive.Application.Memory;

/// <summary>
/// Persistence port of the Memory module (D-015), implemented with EF Core in Infrastructure.
/// The checks the service needs before a write (the current count and a case-insensitive text
/// lookup) are here too, so the service never loads every item to answer them.
/// </summary>
public interface IMemoryRepository
{
    /// <summary>The items, pinned first then newest, optionally only one category.</summary>
    Task<IReadOnlyList<MemoryItem>> ListAsync(MemoryCategory? category, CancellationToken cancellationToken);

    /// <summary>Every item (pinned first, newest first): what a prompt block is built from.</summary>
    Task<IReadOnlyList<MemoryItem>> ListAllAsync(CancellationToken cancellationToken);

    Task<MemoryItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>How many items exist (the 100-item cap).</summary>
    Task<int> CountAsync(CancellationToken cancellationToken);

    /// <summary>Case-insensitive, trimmed text lookup, optionally excluding one item (for updates).</summary>
    Task<bool> TextExistsAsync(string text, Guid? excludingId, CancellationToken cancellationToken);

    Task AddAsync(MemoryItem item, CancellationToken cancellationToken);

    void Remove(MemoryItem item);

    /// <summary>
    /// Saves; a unique-index violation on the normalized text is translated to
    /// <see cref="Common.UniqueConstraintViolationException"/>, never a raw database error.
    /// </summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
