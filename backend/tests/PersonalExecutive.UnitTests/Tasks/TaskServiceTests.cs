using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Domain.Tasks;

namespace PersonalExecutive.UnitTests.Tasks;

public sealed class TaskServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 8);

    private readonly FakeTaskRepository _tasks = new();
    private readonly FakeCategoryRepository _categories = new();
    private readonly TaskService _service;

    public TaskServiceTests()
    {
        _service = new TaskService(_tasks, _categories, new FakeClock(Now, Today));
    }

    private static CreateTaskRequest Create(string? status = null, string? dueDate = null) =>
        new() { Title = "Task", Status = status, DueDate = dueDate };

    [Fact]
    public async Task Creating_a_done_task_sets_completed_at_and_created_equals_updated()
    {
        var response = await _service.CreateAsync(Create(status: "done"), CancellationToken.None);

        Assert.Equal(TaskStatus.Done, response.Status);
        Assert.Equal(Now, response.CompletedAtUtc);
        Assert.Equal(Now, response.CreatedAtUtc);
        Assert.Equal(Now, response.UpdatedAtUtc);
    }

    [Fact]
    public async Task Changing_status_to_done_sets_completed_and_updates_updated_at()
    {
        var created = await _service.CreateAsync(Create(), CancellationToken.None);
        Assert.Null(created.CompletedAtUtc);

        var done = await _service.ChangeStatusAsync(created.Id, new ChangeTaskStatusRequest { Status = "done" }, CancellationToken.None);

        Assert.NotNull(done);
        Assert.Equal(TaskStatus.Done, done.Status);
        Assert.Equal(Now, done.CompletedAtUtc);
        Assert.Equal(Now, done.UpdatedAtUtc);
    }

    [Fact]
    public async Task Changing_status_away_from_done_clears_completed()
    {
        var created = await _service.CreateAsync(Create(status: "done"), CancellationToken.None);
        Assert.NotNull(created.CompletedAtUtc);

        var reopened = await _service.ChangeStatusAsync(created.Id, new ChangeTaskStatusRequest { Status = "inProgress" }, CancellationToken.None);

        Assert.NotNull(reopened);
        Assert.Equal(TaskStatus.InProgress, reopened.Status);
        Assert.Null(reopened.CompletedAtUtc);
    }

    [Fact]
    public async Task Changing_status_of_a_missing_task_returns_null()
    {
        var result = await _service.ChangeStatusAsync(Guid.NewGuid(), new ChangeTaskStatusRequest { Status = "done" }, CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task Overdue_is_computed_with_today_in_the_users_zone()
    {
        var yesterday = await _service.CreateAsync(Create(dueDate: "2026-12-07"), CancellationToken.None);
        var today = await _service.CreateAsync(Create(dueDate: "2026-12-08"), CancellationToken.None);
        var done = await _service.CreateAsync(Create(status: "done", dueDate: "2026-12-07"), CancellationToken.None);

        Assert.True(yesterday.IsOverdue);
        Assert.False(today.IsOverdue);
        Assert.False(done.IsOverdue);
    }

    [Fact]
    public async Task Updating_a_task_replaces_editable_fields_and_keeps_completion_consistent()
    {
        var created = await _service.CreateAsync(Create(status: "done"), CancellationToken.None);

        var updated = await _service.UpdateAsync(
            created.Id,
            new UpdateTaskRequest { Title = "Renamed", Description = "Details", Status = "todo", Priority = "high", DueDate = "2027-01-01" },
            CancellationToken.None);

        Assert.NotNull(updated);
        Assert.Equal("Renamed", updated.Title);
        Assert.Equal("Details", updated.Description);
        Assert.Equal(TaskStatus.Todo, updated.Status);
        Assert.Equal(TaskPriority.High, updated.Priority);
        Assert.Equal(new DateOnly(2027, 1, 1), updated.DueDate);
        Assert.Null(updated.CompletedAtUtc);
        Assert.Equal(Now, updated.UpdatedAtUtc);
    }

    [Fact]
    public async Task Unknown_category_is_a_field_error_on_create()
    {
        var request = new CreateTaskRequest { Title = "Task", CategoryId = Guid.NewGuid() };

        var exception = await Assert.ThrowsAsync<PersonalExecutive.Application.Common.ValidationException>(
            () => _service.CreateAsync(request, CancellationToken.None));

        Assert.Contains("categoryId", exception.Errors.Keys);
        Assert.Empty(_tasks.Items);
    }

    [Fact]
    public async Task Delete_reports_whether_the_task_existed()
    {
        var created = await _service.CreateAsync(Create(), CancellationToken.None);

        Assert.True(await _service.DeleteAsync(created.Id, CancellationToken.None));
        Assert.False(await _service.DeleteAsync(created.Id, CancellationToken.None));
    }
}

public sealed class CategoryServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeCategoryRepository _categories = new();
    private readonly CategoryService _service;

    public CategoryServiceTests()
    {
        _service = new CategoryService(_categories, new FakeClock(Now, new DateOnly(2026, 12, 8)));
    }

    [Fact]
    public async Task Create_assigns_id_and_creation_time()
    {
        var created = await _service.CreateAsync(new CategoryRequest { Name = "Work", Color = "#112233" }, CancellationToken.None);

        Assert.NotEqual(Guid.Empty, created.Id);
        Assert.Equal("Work", created.Name);
        Assert.Equal("#112233", created.Color);
        Assert.Equal(Now, created.CreatedAtUtc);
    }

    [Fact]
    public async Task Duplicate_names_are_rejected_case_insensitively_as_a_name_error()
    {
        await _service.CreateAsync(new CategoryRequest { Name = "Work" }, CancellationToken.None);

        var exception = await Assert.ThrowsAsync<PersonalExecutive.Application.Common.ValidationException>(
            () => _service.CreateAsync(new CategoryRequest { Name = "work" }, CancellationToken.None));

        Assert.Contains("name", exception.Errors.Keys);
        Assert.Single(_categories.Items);
    }

    [Fact]
    public async Task Update_rejects_a_name_used_by_another_category_but_allows_its_own()
    {
        var work = await _service.CreateAsync(new CategoryRequest { Name = "Work" }, CancellationToken.None);
        await _service.CreateAsync(new CategoryRequest { Name = "Home" }, CancellationToken.None);

        var renamed = await _service.UpdateAsync(work.Id, new CategoryRequest { Name = "work" }, CancellationToken.None);
        Assert.Equal("work", renamed?.Name);

        await Assert.ThrowsAsync<PersonalExecutive.Application.Common.ValidationException>(
            () => _service.UpdateAsync(work.Id, new CategoryRequest { Name = "home" }, CancellationToken.None));
    }

    [Fact]
    public async Task List_is_sorted_by_name()
    {
        await _service.CreateAsync(new CategoryRequest { Name = "Zeta" }, CancellationToken.None);
        await _service.CreateAsync(new CategoryRequest { Name = "Alpha" }, CancellationToken.None);

        var list = await _service.ListAsync(CancellationToken.None);

        Assert.Equal(["Alpha", "Zeta"], list.Select(category => category.Name).ToArray());
    }
}
