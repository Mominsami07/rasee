using System.Text.Json;
using PersonalExecutive.Application.Assistant;
using PersonalExecutive.Domain.Assistant;

namespace PersonalExecutive.UnitTests.Assistant;

/// <summary>
/// <see cref="ToolExecutionService"/>: unknown tools, bad JSON, several calls in one response,
/// pending approvals that are never executed, and sanitized errors.
/// </summary>
public sealed class ToolExecutionServiceTests
{
    private readonly FakeAssistantActionRepository _actions = new();
    private readonly FakeAuditLog _audit = new();

    private ToolExecutionService CreateExecutor(ToolRegistry registry) =>
        new(registry, _actions, _audit, ToolTestSetup.Clock());

    private static AiToolCall Call(string name, string arguments, string id = "call_1") => new(id, name, arguments);

    [Fact]
    public async Task An_unknown_tool_is_a_failed_action_with_the_available_tools_and_never_throws()
    {
        var executor = CreateExecutor(ToolTestSetup.AllTools().Registry);

        var action = Assert.Single(await executor.ExecuteAsync(
            Guid.NewGuid(), Guid.NewGuid(), [Call("nuke", "{}")], CancellationToken.None));

        Assert.Equal(AssistantActionStatus.Failed, action.Status);
        Assert.Equal("nuke", action.ToolName);
        Assert.Contains("Unknown tool", action.Errors, StringComparison.Ordinal);
        Assert.Contains("nuke", action.Errors, StringComparison.Ordinal);
        Assert.Contains("create_task", action.Errors, StringComparison.Ordinal);
        var message = ToolJson.BuildToolMessage(action);
        Assert.Contains("\"status\":\"failed\"", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Arguments_that_are_not_json_are_a_failed_action_without_the_parser_text()
    {
        var executor = CreateExecutor(ToolTestSetup.AllTools().Registry);

        var action = Assert.Single(await executor.ExecuteAsync(
            Guid.NewGuid(), Guid.NewGuid(), [Call("get_task", """{"id": """)], CancellationToken.None));

        Assert.Equal(AssistantActionStatus.Failed, action.Status);
        Assert.Contains("arguments", action.Errors, StringComparison.Ordinal);
        Assert.DoesNotContain("```", action.Errors, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_schema_violation_reports_every_bad_field_at_once()
    {
        var executor = CreateExecutor(ToolTestSetup.AllTools().Registry);

        // title has the wrong type and id is missing; both are reported together.
        var action = Assert.Single(await executor.ExecuteAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            [Call("create_task", """{"title": 5, "description": null, "priority": 7}""")],
            CancellationToken.None));

        Assert.Equal(AssistantActionStatus.Failed, action.Status);
        Assert.Contains("title", action.Errors, StringComparison.Ordinal);
        Assert.Contains("priority", action.Errors, StringComparison.Ordinal);
        Assert.Contains("dueDate", action.Errors, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Several_calls_of_one_response_are_executed_in_order_and_each_gets_an_action()
    {
        var (registry, _, _) = ToolTestSetup.AllTools();
        var executor = CreateExecutor(registry);
        var conversationId = Guid.NewGuid();
        var messageId = Guid.NewGuid();

        var executed = await executor.ExecuteAsync(
            conversationId,
            messageId,
            [
                Call("create_task", """{"title":"First","description":null,"priority":null,"status":null,"dueDate":null,"categoryName":null}""", "call_a"),
                Call("list_categories", "{}", "call_b"),
                Call("unknown", "{}", "call_c"),
            ],
            CancellationToken.None);

        Assert.Equal(["call_a", "call_b", "call_c"], executed.Select(action => action.ToolCallId).ToArray());
        Assert.Equal(["Executed", "Executed", "Failed"], executed.Select(action => action.Status.ToString()).ToArray());
        Assert.All(executed, action =>
        {
            Assert.Equal(conversationId, action.ConversationId);
            Assert.Equal(messageId, action.MessageId);
        });
        Assert.Equal(3, _actions.Items.Count);
    }

    [Fact]
    public async Task An_approval_tool_is_stored_as_pending_and_never_executed()
    {
        var tool = new ScriptedTool("scripted", ToolRisk.RequiresApproval, (_, _) => Task.FromResult(ToolResult.Success(null, "ran")));
        var executor = CreateExecutor(TestToolRegistry.Create([tool]));

        var action = Assert.Single(await executor.ExecuteAsync(
            Guid.NewGuid(), Guid.NewGuid(), [Call("scripted", """{"id":"abc"}""")], CancellationToken.None));

        Assert.Equal(AssistantActionStatus.PendingApproval, action.Status);
        Assert.Equal(0, tool.Calls);
        Assert.Contains("abc", action.Arguments, StringComparison.Ordinal);
        Assert.Contains("\"status\":\"pending_approval\"", ToolJson.BuildToolMessage(action), StringComparison.Ordinal);
        Assert.Contains("Not done yet", ToolJson.BuildToolMessage(action), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_approval_tool_with_invalid_arguments_fails_early_and_is_not_stored_for_approval()
    {
        var tool = new ScriptedTool("scripted", ToolRisk.RequiresApproval, (_, _) => Task.FromResult(ToolResult.Success(null, "ran")));
        var executor = CreateExecutor(TestToolRegistry.Create([tool]));

        var action = Assert.Single(await executor.ExecuteAsync(
            Guid.NewGuid(), Guid.NewGuid(), [Call("scripted", """{"id": 5}""")], CancellationToken.None));

        Assert.Equal(AssistantActionStatus.Failed, action.Status);
        Assert.Equal(0, tool.Calls);
        Assert.Contains("id", action.Errors, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_write_tool_that_succeeds_is_audited_and_a_read_tool_is_not()
    {
        var (registry, _, _) = ToolTestSetup.AllTools();
        var executor = CreateExecutor(registry);

        await executor.ExecuteAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            [
                Call("create_task", """{"title":"Audited","description":null,"priority":null,"status":null,"dueDate":null,"categoryName":null}""", "call_a"),
                Call("list_tasks", "{}", "call_b"),
            ],
            CancellationToken.None);

        var entry = Assert.Single(_audit.Entries);
        Assert.Equal("assistant", entry.Actor);
        Assert.Equal("create_task", entry.Action);
        Assert.Equal("executed", entry.Outcome);
        Assert.NotNull(entry.Target);
    }

    [Fact]
    public async Task A_tool_that_throws_never_leaks_its_exception_text_into_the_tool_message()
    {
        var tool = new ScriptedTool(
            "boom",
            ToolRisk.Read,
            (_, _) => throw new InvalidOperationException("Npgsql: Host=db;Password=hunter2"));
        var executor = CreateExecutor(TestToolRegistry.Create([tool]));

        var action = Assert.Single(await executor.ExecuteAsync(
            Guid.NewGuid(), Guid.NewGuid(), [Call("boom", """{"id":null}""")], CancellationToken.None));

        var message = ToolJson.BuildToolMessage(action);
        Assert.Equal(AssistantActionStatus.Failed, action.Status);
        Assert.Contains(ToolJson.InternalErrorMessage, message, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", message, StringComparison.Ordinal);
        Assert.DoesNotContain("Npgsql", message, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", action.Result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_tool_returning_a_clear_failure_keeps_its_message()
    {
        var tool = new ScriptedTool(
            "clear",
            ToolRisk.Read,
            (_, _) => Task.FromResult(ToolResult.Failed("No such item.")));
        var executor = CreateExecutor(TestToolRegistry.Create([tool]));

        var action = Assert.Single(await executor.ExecuteAsync(
            Guid.NewGuid(), Guid.NewGuid(), [Call("clear", """{"id":null}""")], CancellationToken.None));

        Assert.Equal(AssistantActionStatus.Failed, action.Status);
        Assert.Contains("No such item.", ToolJson.BuildToolMessage(action), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_stored_result_is_the_structured_json_with_status_action_id_and_message()
    {
        var (registry, _, _) = ToolTestSetup.AllTools();
        var executor = CreateExecutor(registry);

        var action = Assert.Single(await executor.ExecuteAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            [Call("list_categories", "{}")],
            CancellationToken.None));

        using var result = JsonDocument.Parse(action.Result!);
        Assert.Equal("succeeded", result.RootElement.GetProperty("status").GetString());
        Assert.Equal(action.Id, result.RootElement.GetProperty("actionId").GetGuid());
        Assert.True(result.RootElement.TryGetProperty("data", out _));
        Assert.True(result.RootElement.TryGetProperty("message", out _));
    }
}
