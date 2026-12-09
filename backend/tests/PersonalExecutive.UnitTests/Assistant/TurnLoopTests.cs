using PersonalExecutive.Application.Assistant;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Domain.Assistant;
using PersonalExecutive.UnitTests.Tasks;

namespace PersonalExecutive.UnitTests.Assistant;

/// <summary>
/// The <see cref="ConversationService"/> turn loop with a scripted provider: tool call -> tool
/// result -> final text, the step limit, and a provider failure mid-turn that keeps what the
/// earlier rounds really did.
/// </summary>
public sealed class TurnLoopTests
{
    private readonly FakeConversationRepository _conversations = new();
    private readonly ScriptedAiProvider _provider = new();
    private readonly FakeAssistantActionRepository _actions = new();
    private readonly FakeAuditLog _audit = new();
    private readonly AiOptions _options = new() { MaxHistoryMessages = 30, MaxToolRounds = 3 };
    private readonly ToolRegistry _tools;
    private readonly PersonalExecutive.Application.Tasks.TaskService _taskService;
    private readonly FakeTaskRepository _taskRepository;
    private readonly ConversationService _service;

    public TurnLoopTests()
    {
        var (registry, taskService, taskRepository) = ToolTestSetup.AllTools();
        _tools = registry;
        _taskService = taskService;
        _taskRepository = taskRepository;
        var clock = ToolTestSetup.Clock();
        _service = new ConversationService(
            _conversations,
            _provider,
            new ContextBuilder(clock, _options),
            _tools,
            new ToolExecutionService(_tools, _actions, _audit, clock),
            _actions,
            _options,
            clock);
    }

    private static SendMessageRequest Message(string content) => new() { Content = content };

    private const string CreateTaskArguments =
        """{"title":"Buy milk","description":null,"priority":null,"status":null,"dueDate":null,"categoryName":null}""";

    [Fact]
    public async Task A_tool_call_is_executed_answered_and_followed_by_the_final_text()
    {
        var created = await _service.CreateAsync(new CreateConversationRequest(), CancellationToken.None);
        _provider.Respond(null, new AiToolCall("call_1", "create_task", CreateTaskArguments));
        _provider.Respond("I created the task.");

        var result = await _service.SendMessageAsync(created.Id, Message("Create a task"), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("I created the task.", result.AssistantMessage.Content);
        Assert.Single(_taskRepository.Items);
        var action = Assert.Single(result.Actions);
        Assert.Equal(AssistantActionStatus.Executed, action.Status);

        // user, assistant(tool_calls), tool, assistant(text): 3 new messages after the user one
        Assert.Equal(3, result.AssistantMessages.Count);
        var stored = await _conversations.GetByIdAsync(created.Id, CancellationToken.None);
        Assert.Equal(
            [ConversationRole.User, ConversationRole.Assistant, ConversationRole.Tool, ConversationRole.Assistant],
            stored!.Messages.Select(message => message.Role).ToArray());

        // The second provider call got the tools and the paired history.
        var second = _provider.Requests[1];
        Assert.Equal(10, second.Tools.Count);
        Assert.Contains(second.Messages, message => message.Role == AiRole.Assistant && message.ToolCalls is { Count: 1 });
        Assert.Contains(second.Messages, message => message.Role == AiRole.Tool && message.ToolCallId == "call_1");
    }

    [Fact]
    public async Task The_loop_stops_at_the_step_limit_and_says_so()
    {
        var created = await _service.CreateAsync(new CreateConversationRequest(), CancellationToken.None);

        // Always asks for another tool call: the loop cannot end by itself.
        for (var round = 0; round < _options.MaxToolRounds; round++)
        {
            _provider.Respond(null, new AiToolCall($"call_{round}", "list_categories", "{}"));
        }

        var result = await _service.SendMessageAsync(created.Id, Message("Loop forever"), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(ConversationService.StepLimitMessage, result.AssistantMessage.Content);
        Assert.Equal(_options.MaxToolRounds, _provider.Requests.Count);
        Assert.Equal(_options.MaxToolRounds, result.Actions.Count);

        var stored = await _conversations.GetByIdAsync(created.Id, CancellationToken.None);
        Assert.Equal(ConversationRole.Assistant, stored!.Messages[^1].Role);
        Assert.Equal(ConversationService.StepLimitMessage, stored.Messages[^1].Content);
        Assert.Null(stored.Messages[^1].ToolCalls);
    }

    [Fact]
    public async Task A_provider_failure_in_the_second_round_keeps_the_executed_action_and_stores_no_fake_text()
    {
        var created = await _service.CreateAsync(new CreateConversationRequest(), CancellationToken.None);
        _provider.Respond(null, new AiToolCall("call_1", "create_task", CreateTaskArguments));
        _provider.Fail(AiProviderFailureKind.Unavailable);

        var exception = await Assert.ThrowsAsync<AiProviderException>(
            () => _service.SendMessageAsync(created.Id, Message("Create a task"), CancellationToken.None));

        Assert.Equal(AiProviderFailureKind.Unavailable, exception.Kind);

        // The task and the action really happened and stay recorded.
        Assert.Single(_taskRepository.Items);
        var action = Assert.Single(_actions.Items);
        Assert.Equal(AssistantActionStatus.Executed, action.Status);
        Assert.Single(_audit.Entries);

        // No fabricated assistant text: user, assistant(call), tool.
        var stored = await _conversations.GetByIdAsync(created.Id, CancellationToken.None);
        Assert.Equal(
            [ConversationRole.User, ConversationRole.Assistant, ConversationRole.Tool],
            stored!.Messages.Select(message => message.Role).ToArray());
        Assert.DoesNotContain(stored.Messages, message => message.Role == ConversationRole.Assistant && message.Content is not null);
    }

    [Fact]
    public async Task An_approval_tool_returns_pending_and_the_model_is_told_nothing_was_done()
    {
        var task = await _taskService.CreateAsync(new PersonalExecutive.Application.Tasks.CreateTaskRequest { Title = "Keep me" }, CancellationToken.None);
        var created = await _service.CreateAsync(new CreateConversationRequest(), CancellationToken.None);
        _provider.Respond(null, new AiToolCall("call_1", "delete_task", $$"""{"id":"{{task.Id}}"}"""));
        _provider.Respond("It is waiting for your approval.");

        var result = await _service.SendMessageAsync(created.Id, Message("Delete it"), CancellationToken.None);

        var action = Assert.Single(result!.Actions);
        Assert.Equal(AssistantActionStatus.PendingApproval, action.Status);

        // The tool message the model saw says it is not done yet.
        var toolMessage = (await _conversations.GetByIdAsync(created.Id, CancellationToken.None))!
            .Messages.Single(message => message.Role == ConversationRole.Tool);
        Assert.Contains("pending_approval", toolMessage.Content, StringComparison.Ordinal);
        Assert.Contains("Not done yet", toolMessage.Content, StringComparison.Ordinal);

        // No approval audit entry exists for a pending action.
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task The_response_returns_every_new_message_of_the_turn()
    {
        var created = await _service.CreateAsync(new CreateConversationRequest(), CancellationToken.None);
        _provider.Respond(null, new AiToolCall("call_1", "list_categories", "{}"));
        _provider.Respond("Two categories.");

        var result = await _service.SendMessageAsync(created.Id, Message("List categories"), CancellationToken.None);

        Assert.Equal(3, result!.AssistantMessages.Count);
        Assert.Equal(
            [ConversationRole.Assistant, ConversationRole.Tool, ConversationRole.Assistant],
            result.AssistantMessages.Select(message => message.Role).ToArray());
        Assert.Equal(2, result.AssistantMessages[0].Sequence);
        Assert.Equal(3, result.AssistantMessages[1].Sequence);
        Assert.Equal(4, result.AssistantMessages[2].Sequence);
    }
}
