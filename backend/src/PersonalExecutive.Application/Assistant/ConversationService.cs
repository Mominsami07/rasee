using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Memory;
using PersonalExecutive.Domain.Assistant;

namespace PersonalExecutive.Application.Assistant;

/// <summary>Use cases of the assistant: conversations, one chat turn and its actions.</summary>
public interface IConversationService
{
    Task<ConversationResponse> CreateAsync(
        CreateConversationRequest? request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null);

    Task<IReadOnlyList<ConversationSummaryResponse>> ListAsync(CancellationToken cancellationToken);

    Task<ConversationResponse?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Validates and stores the user message, then runs the turn loop (provider call, tool execution,
    /// provider call again …) and stores every message of it. On a provider failure everything
    /// already stored stays (an executed action is real) and an <see cref="AiProviderException"/> is
    /// thrown, so the user can retry.
    /// </summary>
    Task<SendMessageResponse?> SendMessageAsync(
        Guid conversationId,
        SendMessageRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null);

    /// <summary>All actions of a conversation, newest first, or null when the conversation does not exist.</summary>
    Task<IReadOnlyList<AssistantActionResponse>?> ListActionsAsync(Guid conversationId, CancellationToken cancellationToken);
}

/// <summary>
/// The conversation rules. Titles come from the first user message (no extra model call), the
/// history is rebuilt through <see cref="ContextBuilder"/>, and a failed provider call never leaves a
/// fabricated assistant text behind.
/// <para>
/// One turn is a loop: ask the model; if it requested tool calls, store the assistant message with
/// them, execute the calls (recording an action per call), store one tool message per call, and ask
/// again with the tools. The loop ends when the reply has no tool calls or after
/// <see cref="AiOptions.MaxToolRounds"/> rounds, in which case a stored assistant message says the
/// step limit was reached.
/// </para>
/// </summary>
public sealed class ConversationService(
    IConversationRepository conversations,
    IAiProvider aiProvider,
    ContextBuilder contextBuilder,
    ToolRegistry toolRegistry,
    ToolExecutionService toolExecution,
    IAssistantActionRepository actions,
    AiOptions aiOptions,
    IClock clock,
    IMemoryService? memory = null) : IConversationService
{
    public const int TitleMaxLength = AssistantValidators.TitleMaxLength;

    public const string StepLimitMessage =
        "I stopped because the step limit for one message was reached. Nothing more was done; ask me again if you want to continue.";

    private readonly IMemoryService? _memory = memory;

    public async Task<ConversationResponse> CreateAsync(
        CreateConversationRequest? request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null)
    {
        var title = AssistantValidators.ValidateConversationTitle(request?.Title, bindingErrors);
        var now = clock.UtcNow;

        var conversation = new Conversation
        {
            Id = Guid.NewGuid(),
            Title = title,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };

        await conversations.AddAsync(conversation, cancellationToken);
        await conversations.SaveChangesAsync(cancellationToken);

        return ToResponse(conversation, []);
    }

    public async Task<IReadOnlyList<ConversationSummaryResponse>> ListAsync(CancellationToken cancellationToken) =>
        (await conversations.ListAsync(cancellationToken))
            .Select(conversation => new ConversationSummaryResponse(
                conversation.Id,
                DisplayTitle(conversation.Title),
                conversation.CreatedAtUtc,
                conversation.UpdatedAtUtc))
            .ToArray();

    public async Task<ConversationResponse?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var conversation = await conversations.GetByIdAsync(id, cancellationToken);
        if (conversation is null)
        {
            return null;
        }

        var storedActions = await actions.ListByConversationAsync(id, cancellationToken);
        return ToResponse(conversation, storedActions);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var conversation = await conversations.GetByIdAsync(id, cancellationToken);
        if (conversation is null)
        {
            return false;
        }

        // The FK is ON DELETE CASCADE: the database deletes the messages and actions with the conversation.
        conversations.Remove(conversation);
        await conversations.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<AssistantActionResponse>?> ListActionsAsync(Guid conversationId, CancellationToken cancellationToken)
    {
        if (await conversations.GetByIdAsync(conversationId, cancellationToken) is null)
        {
            return null;
        }

        return (await actions.ListByConversationAsync(conversationId, cancellationToken))
            .Select(AssistantActionMapping.ToResponse)
            .ToArray();
    }

    public async Task<SendMessageResponse?> SendMessageAsync(
        Guid conversationId,
        SendMessageRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        var content = AssistantValidators.ValidateMessageContent(request.Content, bindingErrors);

        var conversation = await conversations.GetByIdAsync(conversationId, cancellationToken);
        if (conversation is null)
        {
            return null;
        }

        var now = clock.UtcNow;
        var userMessage = new ConversationMessage
        {
            Id = Guid.NewGuid(),
            ConversationId = conversation.Id,
            Sequence = conversation.NextSequence(),
            Role = ConversationRole.User,
            Content = content,
            CreatedAtUtc = now,
        };
        conversation.Messages.Add(userMessage);
        conversation.Touch(now);

        // The title of a conversation created without one comes from its first user message.
        if (conversation.Messages.Count(message => message.Role == ConversationRole.User) == 1)
        {
            conversation.Title = TitleFromFirstMessage(content);
        }

        await conversations.SaveChangesAsync(cancellationToken);

        // The user message is saved first. A provider failure (AiProviderException) propagates
        // from the loop with every message and action stored so far kept, so the turn stays
        // retryable and the history is never a half-stored pair.
        var turnMessages = new List<ConversationMessage>();
        var turnActions = new List<AssistantAction>();

        try
        {
            await RunTurnAsync(conversation, turnMessages, turnActions, cancellationToken);
        }
        finally
        {
            // Whatever happened, the messages and actions of the turn that did complete are kept.
            if (turnMessages.Count > 0 || turnActions.Count > 0)
            {
                conversation.Touch(clock.UtcNow);
                await conversations.SaveChangesAsync(CancellationToken.None);
            }
        }

        return new SendMessageResponse(
            ToResponse(userMessage),
            ToResponse(turnMessages.LastOrDefault(message => message.Role == ConversationRole.Assistant && message.ToolCalls is null)
                ?? turnMessages.Last()),
            turnMessages.Select(ToResponse).ToArray(),
            turnActions.Select(AssistantActionMapping.ToResponse).ToArray());
    }

    /// <summary>
    /// The provider/tool loop of one turn. Each round stores its messages before the next provider
    /// call, so a failure in a later round keeps everything the earlier rounds did.
    /// </summary>
    private async Task RunTurnAsync(
        Conversation conversation,
        List<ConversationMessage> turnMessages,
        List<AssistantAction> turnActions,
        CancellationToken cancellationToken)
    {
        var tools = toolRegistry.ToDefinitions();

        // The user's saved notes, loaded once for this turn (never cached) and sent with every
        // round of it. Null when memory is not wired (some unit tests build the service by hand).
        var memoryItems = _memory is null ? null : await _memory.ListAllAsync(cancellationToken);

        for (var round = 0; round < Math.Max(1, aiOptions.MaxToolRounds); round++)
        {
            var history = conversation.Messages.OrderBy(message => message.Sequence).ToArray();
            var recentActions = await actions.ListRecentByConversationAsync(conversation.Id, ContextBuilder.RecentActionLimit, cancellationToken);
            var aiRequest = new AiRequest(contextBuilder.Build(history, recentActions, memoryItems), tools, aiOptions.MaxTokens);

            // A provider failure propagates: the caller maps it to problem details, nothing is fabricated.
            var response = await aiProvider.CompleteAsync(aiRequest, cancellationToken);

            if (response.ToolCalls.Count == 0)
            {
                var text = response.Content ?? string.Empty;
                await StoreAsync(conversation, turnMessages, ConversationRole.Assistant, text, toolCalls: null, toolCallId: null, cancellationToken);
                return;
            }

            // The assistant message carries the calls (the tool messages answer them by id).
            var assistantMessage = await StoreAsync(
                conversation,
                turnMessages,
                ConversationRole.Assistant,
                response.Content,
                MessageJson.SerializeToolCalls(response.ToolCalls),
                toolCallId: null,
                cancellationToken);

            var executed = await toolExecution.ExecuteAsync(conversation.Id, assistantMessage.Id, response.ToolCalls, cancellationToken);
            turnActions.AddRange(executed);

            foreach (var action in executed)
            {
                await StoreAsync(
                    conversation,
                    turnMessages,
                    ConversationRole.Tool,
                    ToolJson.BuildToolMessage(action),
                    toolCalls: null,
                    toolCallId: action.ToolCallId,
                    cancellationToken);
            }
        }

        await StoreAsync(conversation, turnMessages, ConversationRole.Assistant, StepLimitMessage, toolCalls: null, toolCallId: null, cancellationToken);
    }

    /// <summary>Adds one message to the conversation and saves it (sequence order is kept).</summary>
    private async Task<ConversationMessage> StoreAsync(
        Conversation conversation,
        List<ConversationMessage> turnMessages,
        ConversationRole role,
        string? content,
        string? toolCalls,
        string? toolCallId,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var message = new ConversationMessage
        {
            Id = Guid.NewGuid(),
            ConversationId = conversation.Id,
            Sequence = conversation.NextSequence(),
            Role = role,
            Content = content,
            ToolCalls = toolCalls,
            ToolCallId = toolCallId,
            CreatedAtUtc = now,
        };

        conversation.Messages.Add(message);
        conversation.Touch(now);
        turnMessages.Add(message);
        await conversations.SaveChangesAsync(cancellationToken);
        return message;
    }

    /// <summary>
    /// The first user message, at most 60 characters (no extra model call). Newlines and tabs become
    /// spaces; a message that is too long is cut at the last word boundary and ends with "…".
    /// </summary>
    public static string TitleFromFirstMessage(string message)
    {
        ArgumentNullException.ThrowIfNull(message);

        var collapsed = string
            .Join(' ', message.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Trim();

        if (collapsed.Length <= TitleMaxLength)
        {
            return collapsed;
        }

        // Leave room for the ellipsis and prefer the last space, so no word is cut in half.
        var head = collapsed[..TitleMaxLength];
        var lastSpace = head.LastIndexOf(' ');
        var boundary = lastSpace > 0 ? lastSpace : TitleMaxLength - 1;
        var text = collapsed[..boundary].TrimEnd(' ', ',', ';', ':');
        return text.Length == 0 ? "…" : text + "…";
    }

    /// <summary>The title shown by the API; a conversation without a message yet has none stored.</summary>
    public static string DisplayTitle(string? title) => string.IsNullOrWhiteSpace(title) ? "New conversation" : title;

    private static ConversationResponse ToResponse(Conversation conversation, IReadOnlyList<AssistantAction> actions) =>
        new(
            conversation.Id,
            DisplayTitle(conversation.Title),
            conversation.CreatedAtUtc,
            conversation.UpdatedAtUtc,
            conversation.Messages
                .OrderBy(message => message.Sequence)
                .Select(ToResponse)
                .ToArray(),
            actions
                .OrderByDescending(action => action.CreatedAtUtc)
                .ThenByDescending(action => action.Id)
                .Select(AssistantActionMapping.ToResponse)
                .ToArray());

    private static MessageResponse ToResponse(ConversationMessage message) =>
        new(
            message.Id,
            message.Sequence,
            message.Role,
            message.Content,
            message.Role == ConversationRole.Assistant ? MessageJson.ToDtos(message.ToolCalls) : null,
            message.Role == ConversationRole.Tool ? message.ToolCallId : null,
            message.CreatedAtUtc);
}
