namespace PersonalExecutive.Application.Assistant;

/// <summary>The failure classes of the AI provider, independent of HTTP status codes.</summary>
public enum AiProviderFailureKind
{
    /// <summary>No API key is configured; the app still works without the assistant.</summary>
    NotConfigured,

    /// <summary>The key was rejected (401).</summary>
    InvalidKey,

    /// <summary>The account is out of credits (402).</summary>
    InsufficientCredits,

    /// <summary>The configured model is not allowed for this account (403).</summary>
    ModelNotAllowed,

    /// <summary>Rate limited (429), still rate limited after the retries.</summary>
    RateLimited,

    /// <summary>Temporary service failure (5xx, network), still failing after the retries.</summary>
    Unavailable,

    /// <summary>The per-attempt timeout expired, after the retries.</summary>
    Timeout,

    /// <summary>The conversation is too long for the model (context_length_exceeded).</summary>
    ContextTooLong,

    /// <summary>Our request was rejected (400, a bug in the request).</summary>
    BadRequest,
}

/// <summary>
/// A failed AI call. <see cref="Exception.Message"/> is always a safe, user-readable text: it never
/// contains the API key, the raw response body or response headers.
/// </summary>
public sealed class AiProviderException : Exception
{
    public AiProviderException(AiProviderFailureKind kind, string safeMessage, Exception? innerException = null)
        : base(safeMessage, innerException)
    {
        Kind = kind;
    }

    public AiProviderFailureKind Kind { get; }

    /// <summary>The default safe message of a kind (never provider or secret detail).</summary>
    public static string MessageFor(AiProviderFailureKind kind) => kind switch
    {
        AiProviderFailureKind.NotConfigured => "The AI assistant is not configured. Set Ai:ApiKey.",
        AiProviderFailureKind.InvalidKey => "The AI service rejected the API key. Check Ai:ApiKey.",
        AiProviderFailureKind.InsufficientCredits => "The AI service account has insufficient credits.",
        AiProviderFailureKind.ModelNotAllowed => "The configured AI model is not allowed for this account. Check Ai:Model.",
        AiProviderFailureKind.RateLimited => "The AI service is rate limiting requests. Try again in a moment.",
        AiProviderFailureKind.Unavailable => "The AI service is temporarily unavailable. Try again in a moment.",
        AiProviderFailureKind.Timeout => "The AI service did not answer in time. Try again.",
        AiProviderFailureKind.ContextTooLong => "The conversation is too long for the AI model. Start a new conversation or shorten it.",
        _ => "The AI service rejected the request.",
    };
}
