using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Domain.Tasks;

namespace PersonalExecutive.UnitTests.Tasks;

public sealed class TaskQueryValidatorTests
{
    private static TaskQueryRequest Request(
        string? status = null,
        string? priority = null,
        string? categoryId = null,
        string? dueFrom = null,
        string? dueTo = null,
        string? overdue = null,
        string? search = null,
        string? sortBy = null,
        string? sortDir = null,
        string? page = null,
        string? pageSize = null) =>
        new(status, priority, categoryId, dueFrom, dueTo, overdue, search, sortBy, sortDir, page, pageSize);

    [Fact]
    public void Empty_query_uses_the_documented_defaults()
    {
        var query = TaskQueryValidator.Validate(Request());

        Assert.Empty(query.Statuses);
        Assert.Empty(query.Priorities);
        Assert.Equal(TaskSortBy.DueDate, query.SortBy);
        Assert.Equal(SortDirection.Asc, query.SortDir);
        Assert.Equal(1, query.Page);
        Assert.Equal(20, query.PageSize);
    }

    [Fact]
    public void Everything_valid_is_parsed()
    {
        var categoryId = Guid.NewGuid();
        var query = TaskQueryValidator.Validate(Request(
            status: "todo,DONE",
            priority: "high, low",
            categoryId: categoryId.ToString(),
            dueFrom: "2026-01-01",
            dueTo: "2026-12-31",
            overdue: "true",
            search: "  report  ",
            sortBy: "priority",
            sortDir: "desc",
            page: "3",
            pageSize: "50"));

        Assert.Equal([TaskStatus.Todo, TaskStatus.Done], query.Statuses);
        Assert.Equal([TaskPriority.High, TaskPriority.Low], query.Priorities);
        Assert.Equal(categoryId, query.CategoryId);
        Assert.Equal(new DateOnly(2026, 1, 1), query.DueFrom);
        Assert.Equal(new DateOnly(2026, 12, 31), query.DueTo);
        Assert.True(query.Overdue);
        Assert.Equal("report", query.Search);
        Assert.Equal(TaskSortBy.Priority, query.SortBy);
        Assert.Equal(SortDirection.Desc, query.SortDir);
        Assert.Equal(3, query.Page);
        Assert.Equal(50, query.PageSize);
    }

    [Theory]
    [InlineData("0", "page")]
    [InlineData("-1", "page")]
    [InlineData("abc", "page")]
    public void Page_must_be_a_positive_number(string page, string field)
    {
        var exception = Assert.Throws<ValidationException>(() => TaskQueryValidator.Validate(Request(page: page)));

        Assert.Contains(field, exception.Errors.Keys);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("101")]
    [InlineData("x")]
    public void Page_size_must_be_between_1_and_100(string pageSize)
    {
        var exception = Assert.Throws<ValidationException>(() => TaskQueryValidator.Validate(Request(pageSize: pageSize)));

        Assert.Contains("pageSize", exception.Errors.Keys);
    }

    [Fact]
    public void Unknown_sort_by_lists_the_allowed_values()
    {
        var exception = Assert.Throws<ValidationException>(() => TaskQueryValidator.Validate(Request(sortBy: "nope")));

        var message = Assert.Single(exception.Errors["sortBy"]);
        Assert.Contains("dueDate, priority, status, createdAt, updatedAt, title", message, StringComparison.Ordinal);
    }

    [Fact]
    public void Unknown_sort_dir_lists_the_allowed_values()
    {
        var exception = Assert.Throws<ValidationException>(() => TaskQueryValidator.Validate(Request(sortDir: "sideways")));

        var message = Assert.Single(exception.Errors["sortDir"]);
        Assert.Contains("asc, desc", message, StringComparison.Ordinal);
    }

    [Fact]
    public void Search_longer_than_200_characters_is_rejected()
    {
        TaskQueryValidator.Validate(Request(search: new string('s', 200)));

        var exception = Assert.Throws<ValidationException>(() => TaskQueryValidator.Validate(Request(search: new string('s', 201))));
        Assert.Contains("search", exception.Errors.Keys);
    }

    [Fact]
    public void All_query_errors_are_reported_together()
    {
        var exception = Assert.Throws<ValidationException>(() => TaskQueryValidator.Validate(Request(
            status: "nope",
            priority: "nope",
            categoryId: "not-a-guid",
            dueFrom: "x",
            dueTo: "y",
            overdue: "maybe",
            search: new string('s', 201),
            sortBy: "nope",
            sortDir: "nope",
            page: "0",
            pageSize: "1000")));

        Assert.Equal(
            ["categoryId", "dueFrom", "dueTo", "overdue", "page", "pageSize", "priority", "search", "sortBy", "sortDir", "status"],
            exception.Errors.Keys.Order(StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void Due_from_after_due_to_is_a_field_error()
    {
        var exception = Assert.Throws<ValidationException>(() =>
            TaskQueryValidator.Validate(Request(dueFrom: "2026-12-31", dueTo: "2026-01-01")));

        Assert.Contains("dueFrom", exception.Errors.Keys);
    }

    [Fact]
    public void Enum_filters_are_case_insensitive_and_unknown_entries_are_listed_per_value()
    {
        var exception = Assert.Throws<ValidationException>(() => TaskQueryValidator.Validate(Request(status: "TODO,bogus")));

        var message = Assert.Single(exception.Errors["status"]);
        Assert.Contains("bogus", message, StringComparison.Ordinal);
    }
}
