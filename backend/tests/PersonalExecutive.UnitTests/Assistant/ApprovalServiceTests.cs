using System.Text.Json;
using PersonalExecutive.Application.Assistant;
using PersonalExecutive.Domain.Assistant;

namespace PersonalExecutive.UnitTests.Assistant;

/// <summary>
/// <see cref="ApprovalService"/>: approve executes the stored arguments once, reject executes
/// nothing, and a second decision is refused. The real concurrency guarantee is the conditional
/// UPDATE in the database (integration test); here the single-use rule is checked end to end.
/// </summary>
public sealed class ApprovalServiceTests
{
    private readonly FakeAssistantActionRepository _actions = new();
    private readonly FakeAuditLog _audit = new();

    private (ApprovalService Service, ScriptedTool Tool) Create(ToolRisk risk, Func<ToolArguments, Task<ToolResult>>? body = null)
    {
        var tool = new ScriptedTool(
            "scripted",
            risk,
            arguments => body is null ? Task.FromResult(ToolResult.Success(null, "done")) : body(arguments));
        var registry = TestToolRegistry.Create([tool]);
        var clock = ToolTestSetup.Clock();
        return (
            new ApprovalService(_actions, registry, new ToolExecutionService(registry, _actions, _audit, clock), clock),
            tool);
    }

    private AssistantAction Pending(string arguments = """{"id":"abc"}""") =>
        new()
        {
            Id = Guid.NewGuid(),
            ConversationId = Guid.NewGuid(),
            MessageId = Guid.NewGuid(),
            ToolCallId = "call_1",
            ToolName = "scripted",
            Arguments = arguments,
            Risk = ToolRisk.RequiresApproval,
            Status = AssistantActionStatus.PendingApproval,
            Result = ToolJson.SerializeResult(Guid.Empty, ToolResult.PendingApproval("Do it?")),
            CreatedAtUtc = ToolTestSetup.Now,
        };

    [Fact]
    public async Task Approve_executes_the_stored_arguments_and_audits()
    {
        var (service, tool) = Create(ToolRisk.RequiresApproval);
        var action = Pending();
        _actions.Items.Add(action);

        var result = await service.ApproveAsync(action.Id, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, tool.Calls);
        Assert.Equal("abc", tool.LastId);
        Assert.Equal(AssistantActionStatus.ApprovedExecuted, result.Action!.Status);
        Assert.NotNull(result.Action.DecidedAtUtc);

        var audit = Assert.Single(_audit.Entries);
        Assert.Equal("user-approval", audit.Actor);
        Assert.Equal("scripted", audit.Action);
        Assert.Equal("executed", audit.Outcome);
    }

    [Fact]
    public async Task Approve_rejects_nothing_a_second_time()
    {
        var (service, tool) = Create(ToolRisk.RequiresApproval);
        var action = Pending();
        _actions.Items.Add(action);

        Assert.True((await service.ApproveAsync(action.Id, CancellationToken.None)).IsSuccess);

        var second = await service.ApproveAsync(action.Id, CancellationToken.None);

        Assert.False(second.IsSuccess);
        Assert.Equal(ApprovalFailure.NotPending, second.Failure);
        Assert.Equal(1, tool.Calls);
    }

    [Fact]
    public async Task Reject_executes_nothing_and_cannot_be_approved_afterwards()
    {
        var (service, tool) = Create(ToolRisk.RequiresApproval);
        var action = Pending();
        _actions.Items.Add(action);

        var rejected = await service.RejectAsync(action.Id, CancellationToken.None);
        Assert.Equal(AssistantActionStatus.Rejected, rejected.Action!.Status);

        var approveAfterReject = await service.ApproveAsync(action.Id, CancellationToken.None);
        Assert.Equal(ApprovalFailure.NotPending, approveAfterReject.Failure);
        Assert.Equal(0, tool.Calls);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task An_unknown_id_is_not_found()
    {
        var (service, _) = Create(ToolRisk.RequiresApproval);

        Assert.Equal(ApprovalFailure.NotFound, (await service.ApproveAsync(Guid.NewGuid(), CancellationToken.None)).Failure);
        Assert.Equal(ApprovalFailure.NotFound, (await service.RejectAsync(Guid.NewGuid(), CancellationToken.None)).Failure);
    }

    [Fact]
    public async Task An_action_that_is_not_approval_risk_cannot_be_decided()
    {
        var (service, _) = Create(ToolRisk.Read);
        var action = Pending();
        action.Status = AssistantActionStatus.Executed;
        _actions.Items.Add(action);

        Assert.Equal(ApprovalFailure.NotPending, (await service.ApproveAsync(action.Id, CancellationToken.None)).Failure);
    }

    [Fact]
    public async Task A_tool_failure_after_approval_ends_as_approval_failed_with_sanitized_errors()
    {
        var (service, _) = Create(
            ToolRisk.RequiresApproval,
            _ => Task.FromResult(ToolResult.Failed("No task with id 'abc' exists.")));
        var action = Pending();
        _actions.Items.Add(action);

        var result = await service.ApproveAsync(action.Id, CancellationToken.None);

        Assert.Equal(AssistantActionStatus.ApprovalFailed, result.Action!.Status);
        Assert.Contains("No task with id", ToolJson.BuildToolMessage(result.Action), StringComparison.Ordinal);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task A_tool_exception_after_approval_never_leaks_its_text()
    {
        var (service, _) = Create(
            ToolRisk.RequiresApproval,
            _ => throw new InvalidOperationException("Password=secret"));
        var action = Pending();
        _actions.Items.Add(action);

        var result = await service.ApproveAsync(action.Id, CancellationToken.None);

        Assert.Equal(AssistantActionStatus.ApprovalFailed, result.Action!.Status);
        Assert.DoesNotContain("secret", result.Action.Result, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", result.Action.Errors ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stored_arguments_that_are_not_json_fail_cleanly()
    {
        var (service, tool) = Create(ToolRisk.RequiresApproval);
        var action = Pending(arguments: "not json");
        _actions.Items.Add(action);

        var result = await service.ApproveAsync(action.Id, CancellationToken.None);

        Assert.Equal(AssistantActionStatus.ApprovalFailed, result.Action!.Status);
        Assert.Equal(0, tool.Calls);
    }

    /// <summary>A tool whose arguments and body are recorded (the stored arguments must be what runs).</summary>
    private sealed class ScriptedTool(
        string name,
        ToolRisk risk,
        Func<ToolArguments, Task<ToolResult>> body) : IAssistantTool
    {
        public int Calls { get; private set; }

        public ToolArguments? LastArguments { get; private set; }

        public string? LastId { get; private set; }

        public string Name => name;

        public string Description => "A scripted tool.";

        public string ParametersJson => """{"type":"object","properties":{"id":{"type":["string","null"]}},"required":["id"],"additionalProperties":false}""";

        public ToolRisk Risk => risk;

        public Task<ToolResult> ExecuteAsync(ToolArguments arguments, CancellationToken cancellationToken)
        {
            Calls++;
            LastArguments = arguments;
            LastId = arguments.OptionalString("id");
            return body(arguments);
        }
    }
}
