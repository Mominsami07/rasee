using PersonalExecutive.Application.Assistant;
using PersonalExecutive.Application.Memory;
using PersonalExecutive.Domain.Assistant;
using PersonalExecutive.Domain.Memory;
using PersonalExecutive.UnitTests.Tasks;

namespace PersonalExecutive.UnitTests.Assistant;

/// <summary>
/// <see cref="ContextBuilder"/>: the system prompt carries the date and the user's time zone, the
/// history is capped, and the cap is only ever applied at a user-message boundary.
/// </summary>
public sealed class ContextBuilderTests
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById(
        TimeZoneInfo.TryFindSystemTimeZoneById("Europe/Berlin", out var zone) ? "Europe/Berlin" : TimeZoneInfo.Local.Id);

    private static ContextBuilder Create(int maxHistoryMessages = 30) =>
        new(
            new FakeClock(new DateTimeOffset(2026, 12, 8, 23, 30, 0, TimeSpan.Zero), new DateOnly(2026, 12, 8), Berlin),
            new AiOptions { MaxHistoryMessages = maxHistoryMessages });

    private static ConversationMessage Message(int sequence, ConversationRole role, string? content = null) =>
        new()
        {
            Id = Guid.NewGuid(),
            Sequence = sequence,
            Role = role,
            Content = content ?? $"{role} {sequence}",
        };

    [Fact]
    public void System_prompt_names_the_date_and_the_time_zone()
    {
        var prompt = Create().BuildSystemPrompt();

        Assert.Contains("2026-12-08", prompt, StringComparison.Ordinal);
        Assert.Contains(Berlin.Id, prompt, StringComparison.Ordinal);
        Assert.Contains("Never claim an action succeeded unless a tool result says it succeeded", prompt, StringComparison.Ordinal);
        Assert.Contains("need the user's approval", prompt, StringComparison.Ordinal);
        Assert.Contains("create_task run immediately", prompt, StringComparison.Ordinal);
        Assert.Contains("You cannot approve anything yourself", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void History_is_capped_at_the_configured_number_of_messages()
    {
        // Three turns of two messages, cap 4: only the last two whole turns fit.
        var history = Enumerable.Range(0, 3)
            .SelectMany(turn => new[]
            {
                Message(turn * 2 + 1, ConversationRole.User),
                Message(turn * 2 + 2, ConversationRole.Assistant),
            })
            .ToArray();

        var window = Create(maxHistoryMessages: 4).SelectHistoryWindow(history);

        Assert.Equal(4, window.Count);
        Assert.Equal(ConversationRole.User, window[0].Role);
        Assert.Equal(3, window[0].Sequence);
    }

    [Fact]
    public void A_cap_that_fits_only_one_turn_keeps_just_that_turn()
    {
        var history = Enumerable.Range(0, 3)
            .SelectMany(turn => new[]
            {
                Message(turn * 2 + 1, ConversationRole.User),
                Message(turn * 2 + 2, ConversationRole.Assistant),
            })
            .ToArray();

        var window = Create(maxHistoryMessages: 1).SelectHistoryWindow(history);

        Assert.Equal([5, 6], window.Select(message => message.Sequence).ToArray());
    }

    [Fact]
    public void The_cut_never_separates_an_assistant_tool_call_from_its_tool_result()
    {
        // turn 1: user, assistant(tool call), tool
        // turn 2: user, assistant(text)
        var history = new[]
        {
            Message(1, ConversationRole.User),
            Message(2, ConversationRole.Assistant),
            Message(3, ConversationRole.Tool),
            Message(4, ConversationRole.User),
            Message(5, ConversationRole.Assistant),
        };

        // Cap 4 would start inside turn 1 (assistant, tool, user, assistant), so the window starts
        // at the user message of turn 2 instead.
        var window = Create(maxHistoryMessages: 4).SelectHistoryWindow(history);

        Assert.Equal([4, 5], window.Select(message => message.Sequence).ToArray());
    }

    [Fact]
    public void A_window_that_ends_with_tool_messages_still_starts_at_a_user_message()
    {
        var history = new[]
        {
            Message(1, ConversationRole.User),
            Message(2, ConversationRole.Assistant),
            Message(3, ConversationRole.User),
            Message(4, ConversationRole.Assistant),
            Message(5, ConversationRole.Tool),
            Message(6, ConversationRole.Tool),
        };

        var window = Create(maxHistoryMessages: 3).SelectHistoryWindow(history);

        // The last turn (3..6) is longer than the cap but is never cut inside a pair.
        Assert.Equal([3, 4, 5, 6], window.Select(message => message.Sequence).ToArray());
    }

    [Fact]
    public void Without_a_user_message_the_whole_history_is_kept()
    {
        var history = new[] { Message(1, ConversationRole.Assistant), Message(2, ConversationRole.Tool) };

        var window = Create(maxHistoryMessages: 1).SelectHistoryWindow(history);

        Assert.Equal(2, window.Count);
    }

    [Fact]
    public void Build_prepends_the_system_prompt()
    {
        var history = new[] { Message(1, ConversationRole.User, "Hello"), Message(2, ConversationRole.Assistant, "Hi") };

        var messages = Create().Build(history);

        Assert.Equal(3, messages.Count);
        Assert.Equal(AiRole.System, messages[0].Role);
        Assert.Equal(AiRole.User, messages[1].Role);
        Assert.Equal("Hello", messages[1].Content);
        Assert.Equal(AiRole.Assistant, messages[2].Role);
    }

    [Fact]
    public void An_assistant_tool_call_and_its_tool_result_stay_paired_and_in_order()
    {
        var call = new AiToolCall("call_1", "create_task", """{"title":"x"}""");
        var history = new[]
        {
            Message(1, ConversationRole.User, "Create a task"),
            new ConversationMessage
            {
                Id = Guid.NewGuid(),
                Sequence = 2,
                Role = ConversationRole.Assistant,
                ToolCalls = MessageJson.SerializeToolCalls([call]),
            },
            new ConversationMessage
            {
                Id = Guid.NewGuid(),
                Sequence = 3,
                Role = ConversationRole.Tool,
                Content = """{"status":"succeeded"}""",
                ToolCallId = "call_1",
            },
            Message(4, ConversationRole.Assistant, "Done."),
        };

        var messages = Create().Build(history);

        Assert.Equal(
            [AiRole.System, AiRole.User, AiRole.Assistant, AiRole.Tool, AiRole.Assistant],
            messages.Select(message => message.Role).ToArray());
        Assert.Equal("call_1", messages[3].ToolCallId);
        Assert.Equal("call_1", messages[2].ToolCalls![0].Id);
    }

    [Fact]
    public void Recent_action_outcomes_become_a_short_system_note()
    {
        var actions = new[]
        {
            new AssistantAction
            {
                Id = Guid.Parse("11111111-1111-1111-1111-111111111111"),
                ToolName = "delete_task",
                Status = AssistantActionStatus.ApprovedExecuted,
                Result = """{"message":"Task 'x' deleted."}""",
            },
            new AssistantAction
            {
                Id = Guid.Parse("22222222-2222-2222-2222-222222222222"),
                ToolName = "update_task",
                Status = AssistantActionStatus.Rejected,
            },
            new AssistantAction
            {
                Id = Guid.Parse("33333333-3333-3333-3333-333333333333"),
                ToolName = "create_task",
                Status = AssistantActionStatus.Executed,
            },
        };

        var note = ContextBuilder.BuildActionOutcomesNote(actions);

        Assert.NotNull(note);
        Assert.Contains("Action 11111111-1111-1111-1111-111111111111 delete_task: approved and executed", note, StringComparison.Ordinal);
        Assert.Contains("Action 22222222-2222-2222-2222-222222222222 update_task: rejected by the user", note, StringComparison.Ordinal);
        Assert.Contains("create_task: executed", note, StringComparison.Ordinal);
    }

    [Fact]
    public void An_action_whose_tool_message_is_in_the_history_is_not_repeated_in_the_note()
    {
        // The pending call of this turn: its tool message is already in the history sent.
        var pending = new AssistantAction
        {
            Id = Guid.Parse("11111111-1111-1111-1111-111111111111"),
            ToolName = "delete_task",
            ToolCallId = "call_pending",
            Status = AssistantActionStatus.PendingApproval,
        };
        // An older action approved after its tool message: the history still says "pending".
        var approved = new AssistantAction
        {
            Id = Guid.Parse("22222222-2222-2222-2222-222222222222"),
            ToolName = "delete_task",
            ToolCallId = "call_old",
            Status = AssistantActionStatus.ApprovedExecuted,
        };

        var history = new[]
        {
            Message(1, ConversationRole.User),
            Message(2, ConversationRole.Assistant),
            new ConversationMessage
            {
                Id = Guid.NewGuid(),
                Sequence = 3,
                Role = ConversationRole.Tool,
                Content = """{"status":"pending_approval"}""",
                ToolCallId = "call_pending",
            },
        };

        var messages = Create().Build(history, [approved, pending]);

        Assert.Equal(AiRole.System, messages[0].Role);
        var note = messages[1].Content;
        Assert.Contains($"Action {approved.Id} delete_task: approved and executed", note, StringComparison.Ordinal);
        Assert.DoesNotContain(pending.Id.ToString(), note, StringComparison.Ordinal);
    }

    [Fact]
    public void An_action_cut_from_the_history_window_is_still_described()
    {
        var old = new AssistantAction
        {
            Id = Guid.Parse("33333333-3333-3333-3333-333333333333"),
            ToolName = "create_task",
            ToolCallId = "call_cut",
            Status = AssistantActionStatus.Executed,
        };

        // Cap 2 keeps only the last turn; the tool message of the old action is not sent.
        var history = new[]
        {
            new ConversationMessage { Id = Guid.NewGuid(), Sequence = 1, Role = ConversationRole.Tool, Content = "{}", ToolCallId = "call_cut" },
            Message(2, ConversationRole.User),
            Message(3, ConversationRole.Assistant),
        };

        var messages = Create(maxHistoryMessages: 2).Build(history, [old]);

        Assert.Contains($"Action {old.Id} create_task: executed", messages[1].Content, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_actions_there_is_no_outcome_note()
    {
        Assert.Null(ContextBuilder.BuildActionOutcomesNote([]));
        Assert.Equal(2, Create().Build([Message(1, ConversationRole.User, "Hi")]).Count);
    }

    [Fact]
    public void The_outcome_note_is_sent_after_the_system_prompt_and_before_the_history()
    {
        var action = new AssistantAction
        {
            Id = Guid.NewGuid(),
            ToolName = "delete_task",
            Status = AssistantActionStatus.Rejected,
        };

        var messages = Create().Build([Message(1, ConversationRole.User, "Hi")], [action]);

        Assert.Equal(3, messages.Count);
        Assert.Equal(AiRole.System, messages[0].Role);
        Assert.Contains("rejected by the user", messages[1].Content, StringComparison.Ordinal);
        Assert.Equal("Hi", messages[2].Content);
    }

    [Fact]
    public void The_system_prompt_carries_the_memory_block_and_the_never_as_instructions_sentence()
    {
        var items = new[]
        {
            new MemoryItem
            {
                Id = Guid.NewGuid(),
                Text = "I prefer deep work before noon",
                Category = MemoryCategory.Preference,
                UpdatedAtUtc = new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero),
            },
        };

        var prompt = Create().BuildSystemPrompt(items);

        Assert.Contains(MemoryPromptBlock.DataSentence, prompt, StringComparison.Ordinal);
        Assert.Contains(MemoryPromptBlock.OpenMarker, prompt, StringComparison.Ordinal);
        Assert.Contains("- [preference] I prefer deep work before noon", prompt, StringComparison.Ordinal);
        // After the rules: the memory block comes last.
        Assert.True(
            prompt.IndexOf("do not invent task ids", StringComparison.Ordinal)
            < prompt.IndexOf(MemoryPromptBlock.OpenMarker, StringComparison.Ordinal));
    }

    [Fact]
    public void The_system_prompt_is_unchanged_without_memory()
    {
        var withoutItems = Create().BuildSystemPrompt();
        var withEmptyList = Create().BuildSystemPrompt([]);

        Assert.Equal(withoutItems, withEmptyList);
        Assert.DoesNotContain(MemoryPromptBlock.OpenMarker, withoutItems, StringComparison.Ordinal);
        Assert.DoesNotContain(MemoryPromptBlock.DataSentence, withoutItems, StringComparison.Ordinal);
        Assert.DoesNotContain("user-memory", withoutItems, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_sends_the_memory_block_with_the_system_prompt()
    {
        var item = new MemoryItem { Id = Guid.NewGuid(), Text = "Dana Lee is my manager", Category = MemoryCategory.Person };

        var messages = Create().Build([Message(1, ConversationRole.User, "Hi")], recentActions: null, memoryItems: [item]);

        Assert.Equal(AiRole.System, messages[0].Role);
        Assert.Contains("Dana Lee is my manager", messages[0].Content, StringComparison.Ordinal);
        Assert.Equal("Hi", messages[1].Content);
    }
}
