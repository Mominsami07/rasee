using Microsoft.EntityFrameworkCore;
using Npgsql;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Memory;
using PersonalExecutive.Domain.Memory;

namespace PersonalExecutive.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF Core implementation of <see cref="IMemoryRepository"/>. The unique index on
/// <c>lower(trim(text))</c> is the last line of defence against two concurrent saves of the same
/// note: its violation becomes <see cref="UniqueConstraintViolationException"/> so the service can
/// answer a duplicate instead of a 500 (the same pattern as the category names).
/// </summary>
public sealed class MemoryRepository(AppDbContext dbContext) : IMemoryRepository
{
    public async Task<IReadOnlyList<MemoryItem>> ListAsync(MemoryCategory? category, CancellationToken cancellationToken) =>
        await Ordered(dbContext.MemoryItems.AsNoTracking().Where(item => category == null || item.Category == category))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<MemoryItem>> ListAllAsync(CancellationToken cancellationToken) =>
        await Ordered(dbContext.MemoryItems.AsNoTracking()).ToListAsync(cancellationToken);

    public Task<MemoryItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.MemoryItems.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

    public Task<int> CountAsync(CancellationToken cancellationToken) => dbContext.MemoryItems.CountAsync(cancellationToken);

    public Task<bool> TextExistsAsync(string text, Guid? excludingId, CancellationToken cancellationToken)
    {
        var normalized = MemoryItem.Normalize(text);
        return dbContext.MemoryItems.AnyAsync(
            item => item.Text.Trim().ToLower() == normalized && (excludingId == null || item.Id != excludingId),
            cancellationToken);
    }

    public Task AddAsync(MemoryItem item, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        return dbContext.MemoryItems.AddAsync(item, cancellationToken).AsTask();
    }

    public void Remove(MemoryItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        dbContext.MemoryItems.Remove(item);
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsTextUniqueViolation(exception))
        {
            throw new UniqueConstraintViolationException(MemoryTextUniqueIndex);
        }
    }

    /// <summary>The index name of the migration's functional unique index (kept in one place).</summary>
    public const string MemoryTextUniqueIndex = Configurations.MemoryItemConfiguration.TextUniqueIndex;

    /// <summary>Pinned first, then the newest update first; a stable tie-break by id.</summary>
    private static IQueryable<MemoryItem> Ordered(IQueryable<MemoryItem> query) =>
        query
            .OrderByDescending(item => item.Pinned)
            .ThenByDescending(item => item.UpdatedAtUtc)
            .ThenByDescending(item => item.Id);

    private static bool IsTextUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
        };
}
