using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Memory;
using PersonalExecutive.Domain.Assistant;
using PersonalExecutive.Domain.Memory;
using System.Text.Json;

namespace PersonalExecutive.Application.Assistant;

/// <summary>
/// Builds the message list sent to the model for one turn: a system prompt (who the assistant is,
/// today's date and the user's time zone, the tool policy and the honesty rule), a short note of
/// recent action outcomes of the conversation, then the recent history capped at
/// <see cref="AiOptions.MaxHistoryMessages"/>.
/// </summary>
public sealed class ContextBuilder(IClock clock, AiOptions options, CalendarOptions? calendarOptions = null)
{
    public const string AssistantName = "Rasee";

    /// <summary>How many recent actions are described to the model.</summary>
    public const int RecentActionLimit = 5;

    private readonly IClock _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    private readonly AiOptions _options = options ?? throw new ArgumentNullException(nameof(options));
    private readonly CalendarOptions _calendarOptions = calendarOptions ?? new CalendarOptions();

    /// <summary>The system prompt of every request.</summary>
    public string BuildSystemPrompt() => BuildSystemPrompt(memoryItems: null);

    /// <summary>
    /// The system prompt, with the user's saved memory block (D-015) after the rules when there is
    /// any. <paramref name="memoryItems"/> is loaded once per request by the caller (the scoped
    /// conversation service), never cached here: this builder is a singleton.
    /// </summary>
    public string BuildSystemPrompt(IReadOnlyList<MemoryItem>? memoryItems)
    {
        var today = _clock.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var timeZone = _clock.TimeZone.Id;
        var calendarTimeZone = _calendarOptions.ResolveIanaId();

        var rules = $"""
            You are {AssistantName}, a personal executive assistant for one user.
            Today is {today} (date) in the time zone {timeZone}.
            Be concise, helpful and honest. Never claim an action succeeded unless a tool result says it succeeded.
            Tool policy: list_tasks, get_task, list_categories and create_task run immediately.
            update_task, set_task_status, delete_task and remember need the user's approval in the app: when you call them the
            result is "pending_approval" and nothing has happened yet. You cannot approve anything yourself, so tell
            the user it is waiting for their approval instead of saying it is done.
            get_busy_times only reads busy times (no event text). propose_calendar_event only saves a proposal that the
            user approves on the calendar page: never say an event was created or booked, and never claim an event
            exists in Google Calendar because of your own tool.
            The calendar's time zone is {calendarTimeZone}; interpret and write times in it.
            Task data only reaches you through tool results; do not invent task ids, titles or statuses.
            """;

        // The memory block is data about the user: it never changes the rules above, and an empty
        // memory adds nothing at all.
        var memory = MemoryPromptBlock.BuildWithDataSentence(memoryItems ?? []);
        return memory is null ? rules : $"{rules}\n{memory}";
    }

    /// <summary>
    /// The messages of one request: the system prompt, a note of recent action outcomes (when any),
    /// then the last <see cref="AiOptions.MaxHistoryMessages"/> history messages cut only at a
    /// user-message boundary. Cutting there keeps every assistant tool call together with the tool
    /// results that answer it (a cut could otherwise start the history with an orphaned tool message).
    /// </summary>
    public IReadOnlyList<AiMessage> Build(
        IReadOnlyList<ConversationMessage> history,
        IReadOnlyList<AssistantAction>? recentActions = null,
        IReadOnlyList<MemoryItem>? memoryItems = null)
    {
        ArgumentNullException.ThrowIfNull(history);

        var window = SelectHistoryWindow(history);
        var messages = new List<AiMessage> { AiMessage.System(BuildSystemPrompt(memoryItems)) };

        // Only actions whose tool message is NOT in the window are described: an action of this
        // turn already reached the model as its tool message, and saying it twice made the model
        // believe there were two (for example two pending approvals). The note is for outcomes
        // that changed after their tool message (an approval or rejection) or were cut off.
        var outcomes = BuildActionOutcomesNote(recentActions ?? [], window);
        if (outcomes is not null)
        {
            messages.Add(AiMessage.System(outcomes));
        }

        messages.AddRange(window.Select(ToAiMessage));
        return messages;
    }

    /// <summary>
    /// A short note of the latest action outcomes the model cannot see in the history, so it learns
    /// what happened to an approval on the next message ("Action &lt;id&gt; delete_task: approved and
    /// executed"). Null when there is nothing to say.
    /// </summary>
    public static string? BuildActionOutcomesNote(IReadOnlyList<AssistantAction> actions)
        => BuildActionOutcomesNote(actions, sentHistory: null);

    /// <summary>
    /// The note, skipping the actions whose outcome is already in
    /// <paramref name="sentHistory"/>: a tool message of the history that says the same status
    /// word as the action has now ("pending_approval" for a call of this turn, "succeeded" for an
    /// executed one). An action whose status changed after its tool message (approved, rejected,
    /// approval failed) is still described, because the history only shows the old outcome.
    /// </summary>
    public static string? BuildActionOutcomesNote(IReadOnlyList<AssistantAction> actions, IReadOnlyList<ConversationMessage>? sentHistory)
    {
        ArgumentNullException.ThrowIfNull(actions);

        var statusWordsInHistory = CollectToolMessageStatusWords(sentHistory);

        var lines = actions
            .Take(RecentActionLimit)
            .Where(action => !IsAlreadyInHistory(action, statusWordsInHistory))
            .Select(DescribeAction)
            .Where(line => line is not null)
            .ToArray();
        return lines.Length == 0 ? null : $"Recent action outcomes (the latest first):\n{string.Join("\n", lines)}";
    }

    /// <summary>True when a tool message of the history already states the action's current outcome.</summary>
    private static bool IsAlreadyInHistory(
        AssistantAction action,
        IReadOnlyDictionary<string, HashSet<string>> statusWordsInHistory)
    {
        return statusWordsInHistory.TryGetValue(action.ToolCallId, out var words)
            && words.Contains(ToolJson.StatusWord(action.Status));
    }

    /// <summary>The status words of the tool messages of the history, per tool call id.</summary>
    private static Dictionary<string, HashSet<string>> CollectToolMessageStatusWords(IReadOnlyList<ConversationMessage>? history)
    {
        var words = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        if (history is null)
        {
            return words;
        }

        foreach (var message in history)
        {
            if (message.Role != ConversationRole.Tool || string.IsNullOrEmpty(message.ToolCallId))
            {
                continue;
            }

            if (!words.TryGetValue(message.ToolCallId, out var set))
            {
                set = new HashSet<string>(StringComparer.Ordinal);
                words[message.ToolCallId] = set;
            }

            if (ReadStatusWord(message.Content) is { } word)
            {
                set.Add(word);
            }
        }

        return words;
    }

    /// <summary>The <c>status</c> of a tool message (<c>{ "status": ..., "actionId": ... }</c>), or null.</summary>
    private static string? ReadStatusWord(string? toolMessageContent)
    {
        if (string.IsNullOrWhiteSpace(toolMessageContent))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(toolMessageContent);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("status", out var status)
                && status.ValueKind == JsonValueKind.String
                    ? status.GetString()
                    : null;
        }
        catch (JsonException)
        {
            // A tool message of an older format: treat the action as not described.
            return null;
        }
    }

    private static string? DescribeAction(AssistantAction action)
    {
        var outcome = action.Status switch
        {
            AssistantActionStatus.PendingApproval => "still waiting for the user's approval",
            AssistantActionStatus.ApprovedExecuted => "approved and executed",
            AssistantActionStatus.ApprovalFailed => $"approved but failed ({ToolJson.MessageOf(action)})",
            AssistantActionStatus.Rejected => "rejected by the user",
            AssistantActionStatus.Executed => "executed",
            AssistantActionStatus.Failed => $"failed ({ToolJson.MessageOf(action)})",
            _ => null,
        };

        return outcome is null ? null : $"- Action {action.Id} {action.ToolName}: {outcome}.";
    }

    /// <summary>
    /// The tail of <paramref name="history"/> with at most <see cref="AiOptions.MaxHistoryMessages"/>
    /// messages, starting at a user message. Walks backwards from the end and stops before the
    /// user message that would make the window start in the middle of a turn.
    /// </summary>
    public IReadOnlyList<ConversationMessage> SelectHistoryWindow(IReadOnlyList<ConversationMessage> history)
    {
        ArgumentNullException.ThrowIfNull(history);

        var max = Math.Max(1, _options.MaxHistoryMessages);

        // Index just after the last user message at or before the end: the window may not start
        // inside a turn, so a partial turn at the front is dropped instead.
        var start = 0;
        for (var index = history.Count - 1; index >= 0; index--)
        {
            if (history[index].Role == ConversationRole.User)
            {
                start = index;
                break;
            }
        }

        // Extend backwards one whole turn at a time while it still fits.
        while (start > 0)
        {
            var previousTurnStart = -1;
            for (var index = start - 1; index >= 0; index--)
            {
                if (history[index].Role == ConversationRole.User)
                {
                    previousTurnStart = index;
                    break;
                }
            }

            if (previousTurnStart < 0 || history.Count - previousTurnStart > max)
            {
                break;
            }

            start = previousTurnStart;
        }

        // A single turn longer than the cap is still sent whole (it is cut at a pair boundary, never inside one).
        return history.Skip(start).ToArray();
    }

    /// <summary>Maps a stored message to the provider-neutral shape (tool calls stay paired).</summary>
    public static AiMessage ToAiMessage(ConversationMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);

        return message.Role switch
        {
            ConversationRole.User => AiMessage.User(message.Content ?? string.Empty),
            ConversationRole.Assistant => AiMessage.Assistant(message.Content, MessageJson.DeserializeToolCalls(message.ToolCalls)),
            ConversationRole.Tool => AiMessage.Tool(message.ToolCallId ?? string.Empty, message.Content ?? string.Empty),
            _ => throw new ArgumentOutOfRangeException(nameof(message), message.Role, "Unknown conversation role."),
        };
    }
}
