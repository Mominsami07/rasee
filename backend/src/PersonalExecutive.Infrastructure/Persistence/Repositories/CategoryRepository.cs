using Microsoft.EntityFrameworkCore;
using Npgsql;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Domain.Tasks;

namespace PersonalExecutive.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF Core implementation of <see cref="ICategoryRepository"/>. A violated unique index on
/// <c>lower(name)</c> is translated to <see cref="UniqueConstraintViolationException"/> so the
/// application layer can report it as a field error instead of a 500.
/// </summary>
public sealed class CategoryRepository(AppDbContext dbContext) : ICategoryRepository
{
    public async Task<IReadOnlyList<Category>> ListAsync(CancellationToken cancellationToken) =>
        await dbContext.Categories
            .AsNoTracking()
            .OrderBy(category => category.Name)
            .ToListAsync(cancellationToken);

    public Task<Category?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Categories.FirstOrDefaultAsync(category => category.Id == id, cancellationToken);

    public Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Categories.AnyAsync(category => category.Id == id, cancellationToken);

    public Task<bool> NameExistsAsync(string name, Guid? excludingId, CancellationToken cancellationToken)
    {
        var lowered = name.ToLowerInvariant();
        return dbContext.Categories.AnyAsync(
            category => category.Name.ToLower() == lowered && (excludingId == null || category.Id != excludingId),
            cancellationToken);
    }

    public Task AddAsync(Category category, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(category);
        return dbContext.Categories.AddAsync(category, cancellationToken).AsTask();
    }

    public void Remove(Category category)
    {
        ArgumentNullException.ThrowIfNull(category);
        dbContext.Categories.Remove(category);
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsCategoryNameUniqueViolation(exception))
        {
            throw new UniqueConstraintViolationException("ux_categories_name_lower");
        }
    }

    private static bool IsCategoryNameUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
        };
}
