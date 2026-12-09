using System.Text.Json;
using PersonalExecutive.Application.Assistant;
using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Google;
using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Domain.Assistant;
using PersonalExecutive.Domain.Calendar;
using PersonalExecutive.UnitTests.Google;
using PersonalExecutive.UnitTests.Tasks;

namespace PersonalExecutive.UnitTests.Assistant;

/// <summary>Shared pieces of the assistant tool tests: real Tasks services over in-memory repositories.</summary>
internal static class ToolTestSetup
{
    public static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    public static FakeClock Clock() => new(Now, new DateOnly(2026, 12, 8));

    public static (TaskService Tasks, CategoryService Categories, FakeTaskRepository TaskRepository, FakeCategoryRepository CategoryRepository) Tasks()
    {
        var taskRepository = new FakeTaskRepository();
        var categoryRepository = new FakeCategoryRepository();
        var clock = Clock();
        return (
            new TaskService(taskRepository, categoryRepository, clock),
            new CategoryService(categoryRepository, clock),
            taskRepository,
            categoryRepository);
    }

    /// <summary>The ten real tools (seven task tools, two calendar tools, remember) over fresh in-memory data.</summary>
    public static (ToolRegistry Registry, TaskService Tasks, FakeTaskRepository TaskRepository) AllTools()
    {
        var (tasks, categories, taskRepository, _) = Tasks();
        var tools = new IAssistantTool[]
        {
            new PersonalExecutive.Application.Assistant.Tools.ListTasksTool(tasks),
            new PersonalExecutive.Application.Assistant.Tools.GetTaskTool(tasks),
            new PersonalExecutive.Application.Assistant.Tools.ListCategoriesTool(categories),
            new PersonalExecutive.Application.Assistant.Tools.CreateTaskTool(tasks, categories),
            new PersonalExecutive.Application.Assistant.Tools.UpdateTaskTool(tasks, categories),
            new PersonalExecutive.Application.Assistant.Tools.SetTaskStatusTool(tasks),
            new PersonalExecutive.Application.Assistant.Tools.DeleteTaskTool(tasks),
            new PersonalExecutive.Application.Assistant.Tools.GetBusyTimesTool(
                new StubCalendarClient(),
                new FakeGoogleConnectionRepository(),
                new GoogleOptions(),
                new CalendarOptions()),
            new PersonalExecutive.Application.Assistant.Tools.ProposeCalendarEventTool(
                StubCalendarProposalService.Create(),
                new FakeGoogleConnectionRepository(),
                new GoogleOptions(),
                new CalendarOptions()),
            new PersonalExecutive.Application.Assistant.Tools.RememberTool(Memory.MemoryTestSetup.Create().Service),
        };

        return (TestToolRegistry.Create(tools), tasks, taskRepository);
    }

    public static ToolArguments Arguments(string json)
    {
        using var document = JsonDocument.Parse(json);
        return ToolArguments.From(document.RootElement.Clone());
    }
}

/// <summary>A tool with a scripted name, risk and body (for executor and approval tests).</summary>
internal sealed class ScriptedTool(
    string name,
    ToolRisk risk,
    Func<ToolArguments, CancellationToken, Task<ToolResult>> body) : IApprovalRequiredTool
{
    public int Calls { get; private set; }

    public string Name => name;

    public string Description => "A scripted tool.";

    public string ParametersJson => """{"type":"object","properties":{"id":{"type":["string","null"]}},"required":["id"],"additionalProperties":false}""";

    public ToolRisk Risk => risk;

    public Task<ToolResult> ExecuteAsync(ToolArguments arguments, CancellationToken cancellationToken)
    {
        Calls++;
        return body(arguments, cancellationToken);
    }

    public Task<ToolResult> PrepareAsync(ToolArguments arguments, CancellationToken cancellationToken)
    {
        if (arguments.HasErrors)
        {
            return Task.FromResult(ToolResult.Failed("The arguments are invalid.", arguments.ToDictionary()));
        }

        var id = arguments.OptionalString("id");
        return Task.FromResult(ToolResult.PendingApproval($"Do the thing to {id ?? "nothing"}.")
            with
            { Data = JsonDocument.Parse(JsonSerializer.Serialize(new { id })).RootElement.Clone() });
    }
}

/// <summary>Calendar client with no events and no inserts, for tests that only need a tool to exist.</summary>
internal sealed class StubCalendarClient : ICalendarClient
{
    public string Mode => CalendarModes.Fake;

    public Task<IReadOnlyList<CalendarEvent>> ListEventsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CalendarEvent>>([]);

    public Task<CalendarEvent> InsertEventAsync(CalendarEventInsert insert, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("Nothing may be inserted in this stub.");

    public Task<CalendarEvent?> GetEventAsync(string id, CancellationToken cancellationToken) =>
        Task.FromResult<CalendarEvent?>(null);
}

/// <summary>Proposal service with no storage, for tests that only need a tool to exist.</summary>
internal sealed class StubCalendarProposalService : ICalendarProposalService
{
    public static StubCalendarProposalService Create() => new();

    public Task<IReadOnlyList<CalendarProposalResponse>> ListAsync(CalendarProposalStatus? status, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CalendarProposalResponse>>([]);

    public Task<CalendarProposalResponse?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult<CalendarProposalResponse?>(null);

    public Task<CalendarProposalResponse> CreateAsync(
        CalendarProposalRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null) =>
        CreateAsync(request, "user", cancellationToken, bindingErrors);

    public Task<CalendarProposalResponse> CreateAsync(
        CalendarProposalRequest request,
        string source,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null,
        string? sourceRef = null) =>
        throw new InvalidOperationException("Nothing may be stored in this stub.");

    public Task<CalendarProposalResponse?> UpdateAsync(
        Guid id,
        CalendarProposalRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null) =>
        Task.FromResult<CalendarProposalResponse?>(null);

    public Task<CalendarProposalDecisionResult> ApproveAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(CalendarProposalDecisionResult.Fail(CalendarProposalFailure.NotFound));

    public Task<CalendarProposalDecisionResult> RejectAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(CalendarProposalDecisionResult.Fail(CalendarProposalFailure.NotFound));
}
