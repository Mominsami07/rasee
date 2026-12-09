using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Gmail;
using PersonalExecutive.Application.Tasks;
using PersonalExecutive.UnitTests.Assistant;
using PersonalExecutive.UnitTests.Tasks;

namespace PersonalExecutive.UnitTests.Gmail;

/// <summary>
/// Accepting a proposed action item: the user's click creates exactly one task through the Tasks
/// service, the audit entry names the task and the message id only, and a body with several bad
/// fields reports them all at once.
/// </summary>
public sealed class ActionItemServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    private static (ActionItemService Service, FakeTaskRepository Tasks, FakeAuditLog Audit) Create()
    {
        var tasks = new FakeTaskRepository();
        var audit = new FakeAuditLog();
        var taskService = new TaskService(tasks, new FakeCategoryRepository(), new FakeClock(Now, new DateOnly(2026, 12, 8)));
        return (new ActionItemService(taskService, audit), tasks, audit);
    }

    [Fact]
    public async Task Accept_creates_exactly_one_task_and_audits_the_ids_only()
    {
        var (service, tasks, audit) = Create();

        var task = await service.AcceptAsync(
            new AcceptActionItemRequest
            {
                Title = "Pay rent",
                DueDate = "2026-12-31",
                Notes = "December",
                SourceMessageId = "a1b2c3",
            },
            CancellationToken.None);

        Assert.Equal("Pay rent", task.Title);
        Assert.Equal("December", task.Description);
        Assert.Equal(new DateOnly(2026, 12, 31), task.DueDate);
        var stored = Assert.Single(tasks.Items);
        Assert.Equal(task.Id, stored.Id);

        var entry = Assert.Single(audit.Entries);
        Assert.Equal("gmail.action_item.accepted", entry.Action);
        Assert.Equal(task.Id.ToString(), entry.Target);
        Assert.Contains("a1b2c3", entry.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Accept_with_several_invalid_fields_reports_all_of_them_at_once()
    {
        var (service, tasks, audit) = Create();

        var exception = await Assert.ThrowsAsync<ValidationException>(() => service.AcceptAsync(
            new AcceptActionItemRequest
            {
                Title = "   ",
                DueDate = "31.12.2026",
                Notes = new string('n', EmailDraftLimits.NotesMaxLength + 1),
                SourceMessageId = "not an id!",
            },
            CancellationToken.None));

        Assert.True(exception.Errors.ContainsKey("title"));
        Assert.True(exception.Errors.ContainsKey("dueDate"));
        Assert.True(exception.Errors.ContainsKey("notes"));
        Assert.True(exception.Errors.ContainsKey("sourceMessageId"));
        Assert.Empty(tasks.Items);
        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task Accept_merges_json_type_errors_with_the_semantic_ones()
    {
        var (service, _, _) = Create();

        var exception = await Assert.ThrowsAsync<ValidationException>(() => service.AcceptAsync(
            new AcceptActionItemRequest { Title = null, SourceMessageId = "a1b2c3" },
            CancellationToken.None,
            new Dictionary<string, string[]> { ["title"] = ["title must be a string."] }));

        Assert.Equal(["title must be a string."], exception.Errors["title"]);
    }
}
