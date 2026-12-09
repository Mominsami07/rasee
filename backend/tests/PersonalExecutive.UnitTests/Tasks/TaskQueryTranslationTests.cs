using Microsoft.EntityFrameworkCore;
using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Domain.Tasks;
using PersonalExecutive.Infrastructure.Persistence;
using PersonalExecutive.Infrastructure.Persistence.Repositories;

namespace PersonalExecutive.UnitTests.Tasks;

/// <summary>
/// Builds the real repository SQL (no database needed: <c>ToQueryString</c> only translates) to
/// prove that filters, logical sorting and the escaped search are translated by EF Core/Npgsql
/// instead of failing at runtime.
/// </summary>
public sealed class TaskQueryTranslationTests
{
    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=127.0.0.1;Database=translation_only;Username=test")
            .Options;
        return new AppDbContext(options);
    }

    private static string SqlFor(TaskQuery query)
    {
        using var context = CreateContext();
        var tasks = context.Tasks.AsNoTracking().Include(task => task.Category).AsQueryable();

        var sql = TaskRepository
            .ApplySorting(TaskRepository.ApplyFilters(tasks, query, new DateOnly(2026, 12, 8)), query)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToQueryString();

        return sql;
    }

    [Fact]
    public void Enum_list_filters_translate()
    {
        var sql = SqlFor(new TaskQuery
        {
            Statuses = [TaskStatus.Todo, TaskStatus.Done],
            Priorities = [TaskPriority.High],
        });

        // Enum values are compared as their stored text.
        Assert.Contains("todo", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("done", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("high", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("IN", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void Overdue_filter_translates_with_today_as_a_parameter()
    {
        var sql = SqlFor(new TaskQuery { Overdue = true });

        Assert.Contains("due_date", sql, StringComparison.Ordinal);
        Assert.Contains("cancelled", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Search_translates_to_ilike_with_an_escape_clause_and_escaped_wildcards()
    {
        var sql = SqlFor(new TaskQuery { Search = "50%_off" });

        Assert.Contains("ILIKE", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ESCAPE", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("50", sql, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(TaskSortBy.DueDate, SortDirection.Asc)]
    [InlineData(TaskSortBy.DueDate, SortDirection.Desc)]
    [InlineData(TaskSortBy.Priority, SortDirection.Asc)]
    [InlineData(TaskSortBy.Priority, SortDirection.Desc)]
    [InlineData(TaskSortBy.Status, SortDirection.Asc)]
    [InlineData(TaskSortBy.Status, SortDirection.Desc)]
    [InlineData(TaskSortBy.CreatedAt, SortDirection.Asc)]
    [InlineData(TaskSortBy.UpdatedAt, SortDirection.Desc)]
    [InlineData(TaskSortBy.Title, SortDirection.Asc)]
    public void Every_sort_option_translates(TaskSortBy sortBy, SortDirection sortDir)
    {
        var sql = SqlFor(new TaskQuery { SortBy = sortBy, SortDir = sortDir });

        Assert.Contains("ORDER BY", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void Escaping_the_search_text_keeps_the_wildcards_literal()
    {
        Assert.Equal("100\\%", TaskRepository.EscapeLikePattern("100%"));
        Assert.Equal("snake\\_case", TaskRepository.EscapeLikePattern("snake_case"));
        Assert.Equal("a\\\\b", TaskRepository.EscapeLikePattern("a\\b"));
        Assert.Equal("plain", TaskRepository.EscapeLikePattern("plain"));
    }
}
