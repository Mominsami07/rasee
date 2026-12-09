namespace PersonalExecutive.Application.Assistant;

/// <summary>
/// Provider-neutral AI types. The Application layer (and its tests) never mention a concrete
/// provider: SubQ specifics live in <c>SubqAiProvider</c> (Infrastructure).
/// </summary>
public enum AiRole
{
    System,
    User,
    Assistant,
    Tool,
}

/// <summary>
/// One message of a chat completion request. An assistant message may carry
/// <see cref="ToolCalls"/>; a tool message answers one call through <see cref="ToolCallId"/>.
/// </summary>
public sealed record AiMessage(
    AiRole Role,
    string? Content,
    IReadOnlyList<AiToolCall>? ToolCalls = null,
    string? ToolCallId = null)
{
    public static AiMessage System(string content) => new(AiRole.System, content);

    public static AiMessage User(string content) => new(AiRole.User, content);

    public static AiMessage Assistant(string? content, IReadOnlyList<AiToolCall>? toolCalls = null) =>
        new(AiRole.Assistant, content, toolCalls);

    public static AiMessage Tool(string toolCallId, string content) => new(AiRole.Tool, content, ToolCallId: toolCallId);
}

/// <summary>
/// A function tool offered to the model: name, description and a JSON schema (as text, so the
/// Application layer stays independent of any JSON library choice).
/// </summary>
public sealed record AiToolDefinition(string Name, string Description, string ParametersJson);

/// <summary>One tool call requested by the model. <see cref="ArgumentsJson"/> is the raw JSON string.</summary>
public sealed record AiToolCall(string Id, string Name, string ArgumentsJson);

/// <summary>Token usage of one completion. <see cref="CachedPromptTokens"/> is the cached part of the prompt.</summary>
public sealed record AiUsage(int PromptTokens, int CompletionTokens, int CachedPromptTokens);

/// <summary>The provider's answer: text, tool calls, the finish reason and usage.</summary>
public sealed record AiResponse(
    string? Content,
    IReadOnlyList<AiToolCall> ToolCalls,
    string FinishReason,
    AiUsage Usage);

/// <summary>One completion request: the messages, the offered tools (may be empty) and the token budget.</summary>
public sealed record AiRequest(
    IReadOnlyList<AiMessage> Messages,
    IReadOnlyList<AiToolDefinition> Tools,
    int MaxTokens);
