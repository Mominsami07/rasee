using System.Text.Json;
using PersonalExecutive.Application.Assistant;
using PersonalExecutive.Application.Assistant.Tools;
using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Domain.Tasks;
using PersonalExecutive.UnitTests.Tasks;

namespace PersonalExecutive.UnitTests.Assistant;

/// <summary>
/// The task tools against the real Tasks services over in-memory repositories: success,
/// validation with several errors at once, unknown category, not-found and sanitized failures.
/// </summary>
public sealed class TaskToolsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeTaskRepository _taskRepository = new();
    private readonly CategoryLoadingTaskRepository _taskRepositoryWithCategories;
    private readonly FakeCategoryRepository _categoryRepository = new();
    private readonly TaskService _tasks;
    private readonly TaskService _tasksWithCategories;
    private readonly CategoryService _categories;

    public TaskToolsTests()
    {
        var clock = new FakeClock(Now, new DateOnly(2026, 12, 8));
        _taskRepositoryWithCategories = new CategoryLoadingTaskRepository(_taskRepository, _categoryRepository);
        _tasks = new TaskService(_taskRepository, _categoryRepository, clock);
        _tasksWithCategories = new TaskService(_taskRepositoryWithCategories, _categoryRepository, clock);
        _categories = new CategoryService(_categoryRepository, clock);
    }

    /// <summary>The fake task repository, but a task's category comes back loaded like EF's Include does.</summary>
    private sealed class CategoryLoadingTaskRepository(FakeTaskRepository inner, FakeCategoryRepository categories) : ITaskRepository
    {
        public Task<(IReadOnlyList<TaskItem> Items, int TotalCount)> QueryAsync(TaskQuery query, DateOnly today, CancellationToken cancellationToken)
        {
            foreach (var task in inner.Items)
            {
                task.Category = categories.Items.FirstOrDefault(category => category.Id == task.CategoryId);
            }

            return Task.FromResult(((IReadOnlyList<TaskItem>)inner.Items, inner.Items.Count));
        }

        public Task<TaskItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        {
            var task = inner.Items.FirstOrDefault(item => item.Id == id);
            if (task is not null)
            {
                task.Category = categories.Items.FirstOrDefault(category => category.Id == task.CategoryId);
            }

            return Task.FromResult(task);
        }

        public Task<IReadOnlyList<TaskItem>> ListAllAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TaskItem>>(inner.Items);

        public Task AddAsync(TaskItem task, CancellationToken cancellationToken) => inner.AddAsync(task, cancellationToken);

        public void Remove(TaskItem task) => inner.Remove(task);

        public Task SaveChangesAsync(CancellationToken cancellationToken) => inner.SaveChangesAsync(cancellationToken);
    }

    private static ToolArguments Arguments(string json)
    {
        using var document = JsonDocument.Parse(json);
        return ToolArguments.From(document.RootElement.Clone());
    }

    private static JsonElement? Data(ToolResult result) => result.Data;

    private async Task<TaskResponse> SeedTaskAsync(string title, string? status = null)
    {
        var category = _categoryRepository.Items.FirstOrDefault();
        return await _tasks.CreateAsync(
            new CreateTaskRequest { Title = title, Status = status, CategoryId = category?.Id },
            CancellationToken.None);
    }

    // --- create_task ---------------------------------------------------------------------

    [Fact]
    public async Task Create_task_creates_the_task_and_returns_it_compactly()
    {
        _categoryRepository.Items.Add(new Category { Id = Guid.NewGuid(), Name = "Work", CreatedAtUtc = Now });
        var tool = new CreateTaskTool(_tasksWithCategories, _categories);

        var result = await tool.ExecuteAsync(
            Arguments("""{"title":"  Pay rent  ","description":null,"priority":"high","status":null,"dueDate":"2026-12-31","categoryName":"work"}"""),
            CancellationToken.None);

        Assert.Equal(ToolOutcome.Succeeded, result.Outcome);
        var task = Assert.Single(_taskRepository.Items);
        Assert.Equal("Pay rent", task.Title);
        Assert.Equal(TaskPriority.High, task.Priority);
        Assert.Equal(new DateOnly(2026, 12, 31), task.DueDate);
        Assert.Equal("Work", _taskRepository.Items[0].Category?.Name);

        var data = Data(result)!.Value;
        Assert.Equal(task.Id, data.GetProperty("id").GetGuid());
        Assert.Equal("todo", data.GetProperty("status").GetString());
        Assert.Equal("2026-12-31", data.GetProperty("dueDate").GetString());
    }

    [Fact]
    public async Task Create_task_reports_several_validation_errors_at_once()
    {
        var tool = new CreateTaskTool(_tasks, _categories);

        var result = await tool.ExecuteAsync(
            Arguments("""{"title":"   ","priority":"nope","status":"nope","dueDate":"31-12-2026"}"""),
            CancellationToken.None);

        Assert.Equal(ToolOutcome.Failed, result.Outcome);
        Assert.Empty(_taskRepository.Items);
        Assert.NotNull(result.Errors);
        foreach (var field in new[] { "title", "priority", "status", "dueDate" })
        {
            Assert.True(result.Errors.ContainsKey(field), $"missing error for {field}");
        }
    }

    [Fact]
    public async Task Create_task_with_an_unknown_category_fails_and_never_creates_it()
    {
        var tool = new CreateTaskTool(_tasks, _categories);

        var result = await tool.ExecuteAsync(Arguments("""{"title":"Task","categoryName":"Nope"}"""), CancellationToken.None);

        Assert.Equal(ToolOutcome.Failed, result.Outcome);
        Assert.Contains("Unknown category", result.Errors!["categoryName"][0], StringComparison.Ordinal);
        Assert.Empty(_categoryRepository.Items);
        Assert.Empty(_taskRepository.Items);
    }

    // --- list_tasks / get_task / list_categories ------------------------------------------

    [Fact]
    public async Task List_tasks_passes_the_filters_to_the_task_service_and_returns_compact_items()
    {
        await SeedTaskAsync("A", status: "todo");
        await SeedTaskAsync("B", status: "done");
        var recording = new RecordingTaskRepository(_taskRepository);
        var tool = new ListTasksTool(new TaskService(recording, _categoryRepository, new FakeClock(Now, new DateOnly(2026, 12, 8))));

        var result = await tool.ExecuteAsync(
            Arguments("""{"status":"todo","priority":null,"overdue":null,"search":null,"dueFrom":"2026-01-01","dueTo":null}"""),
            CancellationToken.None);

        Assert.Equal(ToolOutcome.Succeeded, result.Outcome);

        // The tool reuses the REST query rules: the filters arrive as a validated TaskQuery.
        var query = Assert.Single(recording.Queries);
        Assert.Equal([PersonalExecutive.Domain.Tasks.TaskStatus.Todo], query.Statuses);
        Assert.Equal(new DateOnly(2026, 1, 1), query.DueFrom);
        Assert.Equal(ListTasksTool.MaxItems, query.PageSize);

        var data = Data(result)!.Value;
        Assert.Equal(2, data.GetProperty("items").GetArrayLength());
        var item = data.GetProperty("items")[0];
        Assert.Equal(JsonValueKind.Null, item.GetProperty("categoryName").ValueKind);
        Assert.Equal(JsonValueKind.Null, item.GetProperty("dueDate").ValueKind);
        Assert.Equal(2, data.GetProperty("totalCount").GetInt32());
        Assert.False(data.GetProperty("truncated").GetBoolean());
    }

    [Fact]
    public async Task List_tasks_marks_a_long_list_as_truncated()
    {
        var many = new ManyTasksRepository(count: ListTasksTool.MaxItems + 5);
        var tool = new ListTasksTool(new TaskService(many, _categoryRepository, new FakeClock(Now, new DateOnly(2026, 12, 8))));

        var result = await tool.ExecuteAsync(Arguments("{}"), CancellationToken.None);

        var data = Data(result)!.Value;
        Assert.Equal(ListTasksTool.MaxItems, data.GetProperty("items").GetArrayLength());
        Assert.True(data.GetProperty("truncated").GetBoolean());
    }

    /// <summary>Records the validated query and delegates to the in-memory repository.</summary>
    private sealed class RecordingTaskRepository(FakeTaskRepository inner) : ITaskRepository
    {
        public List<TaskQuery> Queries { get; } = [];

        public Task<(IReadOnlyList<TaskItem> Items, int TotalCount)> QueryAsync(TaskQuery query, DateOnly today, CancellationToken cancellationToken)
        {
            Queries.Add(query);
            return inner.QueryAsync(query, today, cancellationToken);
        }

        public Task<TaskItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => inner.GetByIdAsync(id, cancellationToken);

        public Task<IReadOnlyList<TaskItem>> ListAllAsync(CancellationToken cancellationToken) => inner.ListAllAsync(cancellationToken);

        public Task AddAsync(TaskItem task, CancellationToken cancellationToken) => inner.AddAsync(task, cancellationToken);

        public void Remove(TaskItem task) => inner.Remove(task);

        public Task SaveChangesAsync(CancellationToken cancellationToken) => inner.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Returns a fixed number of tasks one page at a time, like the real paging does.</summary>
    private sealed class ManyTasksRepository(int count) : ITaskRepository
    {
        public Task<(IReadOnlyList<TaskItem> Items, int TotalCount)> QueryAsync(TaskQuery query, DateOnly today, CancellationToken cancellationToken)
        {
            var items = Enumerable.Range(0, count)
                .Select(index => new TaskItem { Id = Guid.NewGuid(), Title = $"Task {index}" })
                .Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize)
                .ToArray();
            return Task.FromResult(((IReadOnlyList<TaskItem>)items, count));
        }

        public Task<TaskItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult<TaskItem?>(null);

        public Task<IReadOnlyList<TaskItem>> ListAllAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TaskItem>>(
                Enumerable.Range(0, count).Select(index => new TaskItem { Id = Guid.NewGuid(), Title = $"Task {index}" }).ToArray());

        public Task AddAsync(TaskItem task, CancellationToken cancellationToken) => Task.CompletedTask;

        public void Remove(TaskItem task)
        {
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    [Fact]
    public async Task List_tasks_reports_every_invalid_filter()
    {
        var tool = new ListTasksTool(_tasks);

        var result = await tool.ExecuteAsync(
            Arguments("""{"status":"nope","priority":"nope","dueFrom":"x","dueTo":"y","overdue":null,"search":null}"""),
            CancellationToken.None);

        Assert.Equal(ToolOutcome.Failed, result.Outcome);
        foreach (var field in new[] { "status", "priority", "dueFrom", "dueTo" })
        {
            Assert.True(result.Errors!.ContainsKey(field), $"missing error for {field}");
        }
    }

    [Fact]
    public async Task Get_task_returns_the_task_or_fails_clearly()
    {
        var task = await SeedTaskAsync("Find me");
        var tool = new GetTaskTool(_tasks);

        var found = await tool.ExecuteAsync(Arguments($$"""{"id":"{{task.Id}}"}"""), CancellationToken.None);
        Assert.Equal(ToolOutcome.Succeeded, found.Outcome);
        Assert.Equal("Find me", Data(found)!.Value.GetProperty("title").GetString());

        var missing = await tool.ExecuteAsync(Arguments($$"""{"id":"{{Guid.NewGuid()}}"}"""), CancellationToken.None);
        Assert.Equal(ToolOutcome.Failed, missing.Outcome);
        Assert.Contains("No task with id", missing.Message, StringComparison.Ordinal);

        var invalid = await tool.ExecuteAsync(Arguments("""{"id":"not-a-guid"}"""), CancellationToken.None);
        Assert.Equal(ToolOutcome.Failed, invalid.Outcome);
        Assert.True(invalid.Errors!.ContainsKey("id"));
    }

    [Fact]
    public async Task List_categories_returns_every_category()
    {
        _categoryRepository.Items.Add(new Category { Id = Guid.NewGuid(), Name = "Work", Color = "#AABBCC", CreatedAtUtc = Now });
        _categoryRepository.Items.Add(new Category { Id = Guid.NewGuid(), Name = "Home", CreatedAtUtc = Now });
        var tool = new ListCategoriesTool(_categories);

        var result = await tool.ExecuteAsync(Arguments("{}"), CancellationToken.None);

        var items = Data(result)!.Value.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(["Home", "Work"], items.Select(item => item.GetProperty("name").GetString()!).ToArray());
        Assert.Equal("#AABBCC", items[1].GetProperty("color").GetString());
    }

    // --- update_task (approval) -----------------------------------------------------------

    [Fact]
    public async Task Update_task_prepares_the_merged_task_without_changing_anything()
    {
        var task = await SeedTaskAsync("Old title");
        var tool = new UpdateTaskTool(_tasks, _categories);

        var result = await tool.PrepareAsync(Arguments("""{"id":"__ID__","title":"New title","description":null,"priority":null,"status":null,"dueDate":null,"categoryName":null}""".Replace("__ID__", task.Id.ToString(), StringComparison.Ordinal)), CancellationToken.None);

        Assert.Equal(ToolOutcome.PendingApproval, result.Outcome);
        Assert.Equal("Old title", _taskRepository.Items[0].Title);
        Assert.Equal("New title", Data(result)!.Value.GetProperty("title").GetString());
        Assert.Contains("Update task", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Update_task_reports_several_errors_at_once_when_preparing()
    {
        var task = await SeedTaskAsync("A task");
        var tool = new UpdateTaskTool(_tasks, _categories);

        var result = await tool.PrepareAsync(
            Arguments($$"""{"id":"{{task.Id}}","title":"  ","priority":"nope","status":"nope","dueDate":"x","categoryName":null,"description":null}"""),
            CancellationToken.None);

        Assert.Equal(ToolOutcome.Failed, result.Outcome);
        foreach (var field in new[] { "title", "priority", "status", "dueDate" })
        {
            Assert.True(result.Errors!.ContainsKey(field), $"missing error for {field}");
        }
    }

    [Fact]
    public async Task Update_task_fails_for_an_unknown_task_or_category()
    {
        var task = await SeedTaskAsync("A task");
        var tool = new UpdateTaskTool(_tasks, _categories);

        var unknownTask = await tool.PrepareAsync(
            Arguments("""{"id":"11111111-1111-1111-1111-111111111111","title":null,"description":null,"priority":null,"status":null,"dueDate":null,"categoryName":null}"""),
            CancellationToken.None);
        Assert.Equal(ToolOutcome.Failed, unknownTask.Outcome);

        var unknownCategory = await tool.PrepareAsync(
            Arguments($$"""{"id":"{{task.Id}}","title":null,"description":null,"priority":null,"status":null,"dueDate":null,"categoryName":"Nope"}"""),
            CancellationToken.None);
        Assert.Equal(ToolOutcome.Failed, unknownCategory.Outcome);
        Assert.True(unknownCategory.Errors!.ContainsKey("categoryName"));
    }

    [Fact]
    public async Task Update_task_executes_the_stored_full_arguments_after_approval()
    {
        var task = await SeedTaskAsync("Old title");
        var tool = new UpdateTaskTool(_tasks, _categories);

        var result = await tool.ExecuteAsync(
            Arguments($$"""{"id":"{{task.Id}}","title":"New title","description":null,"priority":"urgent","status":"inProgress","dueDate":null,"categoryId":null}"""),
            CancellationToken.None);

        Assert.Equal(ToolOutcome.Succeeded, result.Outcome);
        var stored = _taskRepository.Items[0];
        Assert.Equal("New title", stored.Title);
        Assert.Equal(TaskPriority.Urgent, stored.Priority);
        Assert.Equal(PersonalExecutive.Domain.Tasks.TaskStatus.InProgress, stored.Status);
    }

    // --- set_task_status / delete_task (approval) -------------------------------------------

    [Fact]
    public async Task Set_task_status_prepares_validates_and_executes()
    {
        var task = await SeedTaskAsync("Status task");
        var tool = new SetTaskStatusTool(_tasks);

        var invalid = await tool.PrepareAsync(Arguments($$"""{"id":"{{task.Id}}","status":"nope"}"""), CancellationToken.None);
        Assert.Equal(ToolOutcome.Failed, invalid.Outcome);
        Assert.True(invalid.Errors!.ContainsKey("status"));

        var prepared = await tool.PrepareAsync(Arguments($$"""{"id":"{{task.Id}}","status":"done"}"""), CancellationToken.None);
        Assert.Equal(ToolOutcome.PendingApproval, prepared.Outcome);
        Assert.NotEqual(PersonalExecutive.Domain.Tasks.TaskStatus.Done, _taskRepository.Items[0].Status);

        var executed = await tool.ExecuteAsync(Arguments($$"""{"id":"{{task.Id}}","status":"done"}"""), CancellationToken.None);
        Assert.Equal(ToolOutcome.Succeeded, executed.Outcome);
        Assert.Equal(PersonalExecutive.Domain.Tasks.TaskStatus.Done, _taskRepository.Items[0].Status);
        Assert.NotNull(_taskRepository.Items[0].CompletedAtUtc);
    }

    [Fact]
    public async Task Delete_task_prepares_and_executes()
    {
        var task = await SeedTaskAsync("Delete me");
        var tool = new DeleteTaskTool(_tasks);

        var prepared = await tool.PrepareAsync(Arguments($$"""{"id":"{{task.Id}}"}"""), CancellationToken.None);
        Assert.Equal(ToolOutcome.PendingApproval, prepared.Outcome);
        Assert.Single(_taskRepository.Items);

        var executed = await tool.ExecuteAsync(Arguments($$"""{"id":"{{task.Id}}"}"""), CancellationToken.None);
        Assert.Equal(ToolOutcome.Succeeded, executed.Outcome);
        Assert.Empty(_taskRepository.Items);
    }

    [Fact]
    public async Task Delete_task_fails_clearly_when_the_task_is_gone()
    {
        var tool = new DeleteTaskTool(_tasks);

        var result = await tool.ExecuteAsync(Arguments("""{"id":"11111111-1111-1111-1111-111111111111"}"""), CancellationToken.None);

        Assert.Equal(ToolOutcome.Failed, result.Outcome);
        Assert.Contains("No task with id", result.Message, StringComparison.Ordinal);
    }

    // --- sanitized failures ---------------------------------------------------------------

    [Fact]
    public async Task An_exception_inside_a_tool_becomes_the_fixed_internal_error_never_its_text()
    {
        var actions = new FakeAssistantActionRepository();
        var executor = new ToolExecutionService(
            TestToolRegistry.Create([new ThrowingTool()]),
            actions,
            new FakeAuditLog(),
            new FakeClock(Now, new DateOnly(2026, 12, 8)));

        var executed = await executor.ExecuteAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            [new AiToolCall("call_1", "throwing", "{}")],
            CancellationToken.None);

        var action = Assert.Single(executed);
        Assert.Equal(PersonalExecutive.Domain.Assistant.AssistantActionStatus.Failed, action.Status);
        var message = ToolJson.BuildToolMessage(action);
        Assert.Contains(ToolJson.InternalErrorMessage, message, StringComparison.Ordinal);
        Assert.DoesNotContain("password", message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secret", message, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class ThrowingTool : IAssistantTool
    {
        public string Name => "throwing";

        public string Description => "Throws.";

        public string ParametersJson => """{"type":"object","properties":{},"required":[],"additionalProperties":false}""";

        public PersonalExecutive.Domain.Assistant.ToolRisk Risk => PersonalExecutive.Domain.Assistant.ToolRisk.Read;

        public Task<ToolResult> ExecuteAsync(ToolArguments arguments, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("connection string: Host=x;Password=secret");
    }
}
