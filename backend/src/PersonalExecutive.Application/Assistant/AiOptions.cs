namespace PersonalExecutive.Application.Assistant;

/// <summary>
/// The AI settings the Application layer needs. Bound from <c>Ai:*</c> configuration in the API
/// project; kept here so the context builder and the provider share one shape.
/// </summary>
public sealed class AiOptions
{
    public const string SectionName = "Ai";

    public const string ModelPrefix = "subq-savant-";

    public const string DefaultModel = "subq-savant-1.4";

    public const string DefaultBaseUrl = "https://api.subq.ai/v1";

    /// <summary>API base URL, without a trailing slash (https; http only for a loopback capture server).</summary>
    public string BaseUrl { get; set; } = DefaultBaseUrl;

    /// <summary>The API key. Only from user-secrets or the environment; never committed.</summary>
    public string? ApiKey { get; set; }

    /// <summary>Must start with <c>subq-savant-</c> (never <c>subq-snap-*</c> or <c>-latest</c>).</summary>
    public string Model { get; set; } = DefaultModel;

    /// <summary><c>low</c>, <c>high</c> or <c>max</c>.</summary>
    public string ReasoningEffort { get; set; } = "low";

    public int MaxTokens { get; set; } = 8000;

    /// <summary>Timeout of one attempt.</summary>
    public int RequestTimeoutSeconds { get; set; } = 120;

    /// <summary>Retries after the first attempt (0 means one attempt).</summary>
    public int MaxRetries { get; set; } = 2;

    /// <summary>Maximum number of model rounds per user message (tools are S2-02).</summary>
    public int MaxToolRounds { get; set; } = 5;

    /// <summary>How many stored messages of the history are sent (cut at a user-message boundary).</summary>
    public int MaxHistoryMessages { get; set; } = 30;
}
