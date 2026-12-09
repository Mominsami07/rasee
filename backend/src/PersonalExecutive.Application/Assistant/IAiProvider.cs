namespace PersonalExecutive.Application.Assistant;

/// <summary>Whether the assistant can be used, what model it would use and, if not, why.</summary>
public sealed record AiProviderStatus(bool Configured, string Model, string? Reason);

/// <summary>
/// The AI provider port. Implemented by <c>SubqAiProvider</c> (Infrastructure) and by scripted
/// fakes in tests. <see cref="Status"/> must never contain the API key.
/// </summary>
public interface IAiProvider
{
    AiProviderStatus Status { get; }

    /// <summary>
    /// Runs one completion. Failures are reported as <see cref="AiProviderException"/> with a safe
    /// message (never the key, the raw response body or headers).
    /// </summary>
    Task<AiResponse> CompleteAsync(AiRequest request, CancellationToken cancellationToken);
}
