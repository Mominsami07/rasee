using PersonalExecutive.Application.Assistant;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Memory;
using PersonalExecutive.Domain.Assistant;
using PersonalExecutive.Domain.Memory;
using PersonalExecutive.UnitTests.Memory;
using PersonalExecutive.UnitTests.Tasks;

namespace PersonalExecutive.UnitTests.Assistant;

/// <summary>Clock whose instant and date can be advanced, for ordering tests.</summary>
internal sealed class MutableClock(DateTimeOffset now) : IClock
{
    public DateTimeOffset UtcNow { get; private set; } = now;

    public DateOnly Today => DateOnly.FromDateTime(UtcNow.UtcDateTime);

    public TimeZoneInfo TimeZone => TimeZoneInfo.Utc;

    public void Advance(TimeSpan by) => UtcNow += by;
}

/// <summary>
/// <see cref="ConversationService"/> rules: titles, history sent to the provider, the turn loop
/// (tool calls, results, step limit), and the failure path that keeps the user message and stores
/// no fabricated reply.
/// </summary>
public sealed class ConversationServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeConversationRepository _conversations = new();
    private readonly ScriptedAiProvider _provider = new();
    private readonly FakeAssistantActionRepository _actions = new();
    private readonly FakeAuditLog _audit = new();
    private readonly AiOptions _options = new() { MaxHistoryMessages = 30 };
    private readonly ConversationService _service;

    public ConversationServiceTests()
    {
        var clock = new FakeClock(Now, new DateOnly(2026, 12, 8));
        var tools = TestToolRegistry.Create([]);
        _service = new ConversationService(
            _conversations,
            _provider,
            new ContextBuilder(clock, _options),
            tools,
            new ToolExecutionService(tools, _actions, _audit, clock),
            _actions,
            _options,
            clock);
    }

    private static SendMessageRequest Message(string content) => new() { Content = content };

    [Fact]
    public async Task The_first_user_message_titles_the_conversation_trimmed_to_60_chars()
    {
        var created = await _service.CreateAsync(new CreateConversationRequest(), CancellationToken.None);
        Assert.Equal("New conversation", created.Title);

        var longText = new string('x', 80);
        _provider.Respond("ok");
        await _service.SendMessageAsync(created.Id, Message(longText), CancellationToken.None);

        var stored = await _conversations.GetByIdAsync(created.Id, CancellationToken.None);
        Assert.Equal(60, stored!.Title!.Length);
    }

    [Fact]
    public async Task An_explicit_title_is_kept()
    {
        var created = await _service.CreateAsync(new CreateConversationRequest { Title = "  Planning  " }, CancellationToken.None);

        Assert.Equal("Planning", created.Title);
    }

    [Fact]
    public void TitleFromFirstMessage_trims_and_caps()
    {
        Assert.Equal("Short", ConversationService.TitleFromFirstMessage("  Short  "));
        Assert.Equal(60, ConversationService.TitleFromFirstMessage(new string('a', 100)).Length);
    }

    [Fact]
    public void TitleFromFirstMessage_leaves_a_fitting_message_unchanged()
    {
        var message = "Which of my tasks are overdue?";

        Assert.Equal(message, ConversationService.TitleFromFirstMessage(message));
        Assert.DoesNotContain("…", ConversationService.TitleFromFirstMessage(message));
    }

    [Fact]
    public void TitleFromFirstMessage_cuts_a_long_sentence_at_a_word_boundary()
    {
        var title = ConversationService.TitleFromFirstMessage(
            "Which of my tasks are overdue? Also add a task to call the tax office tomorrow morning");

        Assert.True(title.Length <= ConversationService.TitleMaxLength, $"Length was {title.Length}.");
        Assert.EndsWith("…", title);

        // Whole words only: the text before the ellipsis is a prefix of the message ending at a space.
        var text = title[..^1];
        Assert.StartsWith(text, "Which of my tasks are overdue? Also add a task to call the tax office tomorrow morning");
        Assert.False(char.IsWhiteSpace(text[^1]));
        Assert.False(text.EndsWith(' '));
        Assert.DoesNotContain("  ", text);
        Assert.Contains(" ", text);
    }

    [Fact]
    public void TitleFromFirstMessage_cuts_one_long_word()
    {
        var title = ConversationService.TitleFromFirstMessage(new string('a', 100));

        Assert.Equal(new string('a', ConversationService.TitleMaxLength - 1) + "…", title);
        Assert.Equal(ConversationService.TitleMaxLength, title.Length);
    }

    [Fact]
    public void TitleFromFirstMessage_turns_newlines_and_tabs_into_single_spaces()
    {
        Assert.Equal(
            "First line second line third",
            ConversationService.TitleFromFirstMessage("First line\nsecond\tline\r\n\r\nthird"));

        // Also collapsed when the message is too long, so the cut still happens at a word boundary.
        var title = ConversationService.TitleFromFirstMessage(
            "Call the tax office\nabout the refund\tand then book a table for dinner on Friday");
        Assert.True(title.Length <= ConversationService.TitleMaxLength, $"Length was {title.Length}.");
        Assert.DoesNotContain("\n", title);
        Assert.DoesNotContain("\t", title);
        Assert.EndsWith("…", title);
    }

    [Fact]
    public async Task A_turn_stores_the_user_message_then_the_reply_in_sequence_and_sends_the_history()
    {
        var created = await _service.CreateAsync(new CreateConversationRequest(), CancellationToken.None);
        _provider.Respond("First reply");
        await _service.SendMessageAsync(created.Id, Message("First question"), CancellationToken.None);

        _provider.Respond("Second reply");
        var result = await _service.SendMessageAsync(created.Id, Message("Second question"), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(3, result.UserMessage.Sequence);
        Assert.Equal(4, result.AssistantMessage.Sequence);
        Assert.Equal(ConversationRole.Assistant, result.AssistantMessage.Role);
        Assert.Equal("Second reply", result.AssistantMessage.Content);

        // The provider saw the system prompt plus the two earlier messages and the new one.
        var sent = _provider.Requests[1].Messages;
        Assert.Equal(4, sent.Count);
        Assert.Equal(AiRole.System, sent[0].Role);
        Assert.Equal("First question", sent[1].Content);
        Assert.Equal("First reply", sent[2].Content);
        Assert.Equal("Second question", sent[3].Content);
        Assert.Empty(_provider.Requests[1].Tools);
        Assert.Equal(_options.MaxTokens, _provider.Requests[1].MaxTokens);
    }

    [Fact]
    public async Task An_unknown_tool_call_is_recorded_as_a_failed_action_and_answered_as_a_tool_message()
    {
        var created = await _service.CreateAsync(new CreateConversationRequest(), CancellationToken.None);
        _provider.Respond(null, new AiToolCall("call_1", "delete_everything", "{}"));
        _provider.Respond("I cannot do that.");

        var result = await _service.SendMessageAsync(created.Id, Message("Delete everything"), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("I cannot do that.", result.AssistantMessage.Content);
        var action = Assert.Single(result.Actions);
        Assert.Equal(AssistantActionStatus.Failed, action.Status);
        Assert.Equal("delete_everything", action.ToolName);

        var stored = await _conversations.GetByIdAsync(created.Id, CancellationToken.None);
        Assert.Equal(
            [ConversationRole.User, ConversationRole.Assistant, ConversationRole.Tool, ConversationRole.Assistant],
            stored!.Messages.Select(message => message.Role).ToArray());
        var toolMessage = stored.Messages[2];
        Assert.Equal("call_1", toolMessage.ToolCallId);
        Assert.Contains("\"status\":\"failed\"", toolMessage.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_provider_failure_keeps_the_user_message_stores_no_reply_and_can_be_retried()
    {
        var created = await _service.CreateAsync(new CreateConversationRequest(), CancellationToken.None);
        _provider.Fail(AiProviderFailureKind.InvalidKey);

        var exception = await Assert.ThrowsAsync<AiProviderException>(
            () => _service.SendMessageAsync(created.Id, Message("Hello?"), CancellationToken.None));
        Assert.Equal(AiProviderFailureKind.InvalidKey, exception.Kind);

        var stored = await _conversations.GetByIdAsync(created.Id, CancellationToken.None);
        var userMessage = Assert.Single(stored!.Messages);
        Assert.Equal(ConversationRole.User, userMessage.Role);
        Assert.Equal("Hello?", userMessage.Content);

        // Retry: the next turn works and the history stays valid.
        _provider.Respond("Sorry, I am back.");
        var retried = await _service.SendMessageAsync(created.Id, Message("Hello again"), CancellationToken.None);
        Assert.Equal("Sorry, I am back.", retried!.AssistantMessage.Content);
    }

    [Fact]
    public async Task Invalid_content_is_rejected_before_anything_is_stored_or_sent()
    {
        var created = await _service.CreateAsync(new CreateConversationRequest(), CancellationToken.None);
        var savesBefore = _conversations.SaveCount;

        await Assert.ThrowsAsync<ValidationException>(
            () => _service.SendMessageAsync(created.Id, Message("   "), CancellationToken.None));

        Assert.Empty((await _conversations.GetByIdAsync(created.Id, CancellationToken.None))!.Messages);
        Assert.Empty(_provider.Requests);
        Assert.Equal(savesBefore, _conversations.SaveCount);
    }

    [Fact]
    public async Task A_missing_conversation_returns_null()
    {
        Assert.Null(await _service.SendMessageAsync(Guid.NewGuid(), Message("Hello"), CancellationToken.None));
        Assert.Null(await _service.GetAsync(Guid.NewGuid(), CancellationToken.None));
        Assert.False(await _service.DeleteAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task The_list_is_most_recent_first()
    {
        var clock = new MutableClock(Now);
        var tools = TestToolRegistry.Create([]);
        var service = new ConversationService(
            _conversations,
            _provider,
            new ContextBuilder(clock, _options),
            tools,
            new ToolExecutionService(tools, _actions, _audit, clock),
            _actions,
            _options,
            clock);

        var first = await service.CreateAsync(new CreateConversationRequest { Title = "First" }, CancellationToken.None);
        clock.Advance(TimeSpan.FromMinutes(1));
        var second = await service.CreateAsync(new CreateConversationRequest { Title = "Second" }, CancellationToken.None);

        var list = await service.ListAsync(CancellationToken.None);

        Assert.Equal([second.Id, first.Id], list.Select(item => item.Id).ToArray());
    }

    [Fact]
    public async Task A_pending_action_reaches_the_next_round_once_as_its_tool_message_not_in_the_note()
    {
        var (registry, tasksService, _) = ToolTestSetup.AllTools();
        var clock = new FakeClock(Now, new DateOnly(2026, 12, 8));
        var service = new ConversationService(
            _conversations,
            _provider,
            new ContextBuilder(clock, _options),
            registry,
            new ToolExecutionService(registry, _actions, _audit, clock),
            _actions,
            _options,
            clock);

        var task = await tasksService.CreateAsync(
            new PersonalExecutive.Application.Tasks.CreateTaskRequest { Title = "Delete me" },
            CancellationToken.None);

        var created = await service.CreateAsync(new CreateConversationRequest(), CancellationToken.None);
        _provider.Respond(
            "I need your approval first.",
            new AiToolCall("call_pending", "delete_task", $$"""{"id":"{{task.Id}}"}"""));
        _provider.Respond("It waits for your approval.");

        var result = await service.SendMessageAsync(created.Id, Message("Delete my task"), CancellationToken.None);

        var pending = Assert.Single(result!.Actions);
        Assert.Equal(AssistantActionStatus.PendingApproval, pending.Status);
        Assert.Equal(2, _provider.Requests.Count);

        // Round two: the tool message carries the pending result exactly once ...
        var second = _provider.Requests[1].Messages;
        var toolMessages = second.Where(message => message.Role == AiRole.Tool).ToArray();
        var toolMessage = Assert.Single(toolMessages);
        Assert.Equal("call_pending", toolMessage.ToolCallId);
        Assert.Contains("\"status\":\"pending_approval\"", toolMessage.Content, StringComparison.Ordinal);

        // ... and the outcomes note does not mention the same action.
        var notes = second
            .Where(message => message.Role == AiRole.System)
            .Skip(1)
            .Select(note => note.Content ?? string.Empty)
            .ToArray();
        Assert.DoesNotContain(notes, note => note.Contains(pending.Id.ToString(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_older_action_decided_after_its_tool_message_is_described_in_the_note()
    {
        var (registry, tasksService, _) = ToolTestSetup.AllTools();
        var clock = new FakeClock(Now, new DateOnly(2026, 12, 8));
        var service = new ConversationService(
            _conversations,
            _provider,
            new ContextBuilder(clock, _options),
            registry,
            new ToolExecutionService(registry, _actions, _audit, clock),
            _actions,
            _options,
            clock);

        var task = await tasksService.CreateAsync(
            new PersonalExecutive.Application.Tasks.CreateTaskRequest { Title = "Delete me" },
            CancellationToken.None);

        var created = await service.CreateAsync(new CreateConversationRequest(), CancellationToken.None);
        _provider.Respond(null, new AiToolCall("call_old", "delete_task", $$"""{"id":"{{task.Id}}"}"""));
        _provider.Respond("It waits for your approval.");
        var first = await service.SendMessageAsync(created.Id, Message("Delete my task"), CancellationToken.None);
        var pending = Assert.Single(first!.Actions);
        Assert.Equal(AssistantActionStatus.PendingApproval, pending.Status);

        // The user approves it: the tool message in the history still says pending.
        var stored = await _actions.GetByIdAsync(pending.Id, CancellationToken.None);
        Assert.NotNull(stored);
        stored.Status = AssistantActionStatus.ApprovedExecuted;
        stored.Result = ToolJson.SerializeResult(pending.Id, ToolResult.Success(null, "Task deleted."));

        _provider.Respond("Done.");
        await service.SendMessageAsync(created.Id, Message("Thanks"), CancellationToken.None);

        var messages = _provider.Requests[^1].Messages;
        var notes = messages
            .Where(message => message.Role == AiRole.System)
            .Skip(1)
            .Select(note => note.Content ?? string.Empty)
            .ToArray();
        var note = Assert.Single(notes);
        Assert.Contains($"Action {pending.Id} delete_task: approved and executed", note, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Delete_removes_the_conversation()
    {
        var created = await _service.CreateAsync(new CreateConversationRequest(), CancellationToken.None);

        Assert.True(await _service.DeleteAsync(created.Id, CancellationToken.None));
        Assert.Null(await _service.GetAsync(created.Id, CancellationToken.None));
    }

    [Fact]
    public async Task The_chat_request_carries_the_saved_memory_once_loaded_for_the_turn()
    {
        var clock = new FakeClock(Now, new DateOnly(2026, 12, 8));
        var (memory, repository) = MemoryTestSetup.Create();
        repository.Items.Add(MemoryTestSetup.Item("I prefer deep work before noon", MemoryCategory.Preference));
        var tools = TestToolRegistry.Create([]);
        var service = new ConversationService(
            _conversations,
            _provider,
            new ContextBuilder(clock, _options),
            tools,
            new ToolExecutionService(tools, _actions, _audit, clock),
            _actions,
            _options,
            clock,
            memory);

        var created = await service.CreateAsync(new CreateConversationRequest(), CancellationToken.None);
        _provider.Respond("Noted.");
        await service.SendMessageAsync(created.Id, Message("Hello"), CancellationToken.None);

        var system = _provider.Requests[0].Messages[0];
        Assert.Equal(AiRole.System, system.Role);
        Assert.Contains(MemoryPromptBlock.DataSentence, system.Content, StringComparison.Ordinal);
        Assert.Contains("I prefer deep work before noon", system.Content, StringComparison.Ordinal);
    }
}
