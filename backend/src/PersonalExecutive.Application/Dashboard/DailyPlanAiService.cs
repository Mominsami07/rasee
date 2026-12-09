using Microsoft.Extensions.Logging;
using PersonalExecutive.Application.Assistant;

namespace PersonalExecutive.Application.Dashboard;

/// <summary>
/// The <b>only</b> class that calls the AI provider for a daily plan (D-014). It builds the
/// <see cref="AiRequest"/> itself with an <b>empty tool list</b>: the task titles can carry email
/// text, so this call must never be able to act. <see cref="EnsureNoTools"/> throws when a request
/// with tools would be built, which is a programming error, not a user error.
/// <para>
/// Logging is metadata only (the date, the task count, the message count and the answer size),
/// never the prompt or the answer content.
/// </para>
/// </summary>
public sealed class DailyPlanAiService(
    IAiProvider aiProvider,
    AiOptions aiOptions,
    ILogger<DailyPlanAiService> logger)
{
    private readonly IAiProvider _aiProvider = aiProvider ?? throw new ArgumentNullException(nameof(aiProvider));
    private readonly AiOptions _aiOptions = aiOptions ?? throw new ArgumentNullException(nameof(aiOptions));
    private readonly ILogger<DailyPlanAiService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    /// <summary>The model id of the planning call (stored with the plan).</summary>
    public string Model => _aiOptions.Model;

    /// <summary>The request of one plan: exactly two messages (system rules, the day's facts) and no tools.</summary>
    public AiRequest BuildRequest(DailyPlanInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var request = new AiRequest(
            [
                AiMessage.System(DailyPlanPrompt.SystemMessage),
                AiMessage.User(DailyPlanPrompt.UserMessage(input)),
            ],
            Tools: [],
            MaxTokens: _aiOptions.MaxTokens);

        EnsureNoTools(request);
        return request;
    }

    /// <summary>
    /// The guard of D-009/D-014: task data is untrusted and must never reach a model call that can
    /// act. A request with tools is a programming error, so it throws instead of being sent.
    /// </summary>
    public static void EnsureNoTools(AiRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Tools.Count > 0)
        {
            throw new InvalidOperationException("A daily plan AI request must never carry tools.");
        }
    }

    /// <summary>
    /// Runs the one planning call and returns the model's text (trimmed). An empty answer is
    /// <see cref="DailyPlanAnswerException"/>: nothing is stored for it.
    /// </summary>
    public async Task<string> CompleteAsync(DailyPlanInput input, CancellationToken cancellationToken)
    {
        var request = BuildRequest(input);

        _logger.LogInformation(
            "Daily plan AI call: date {Date}, {TaskCount} task(s), {MessageCount} message(s).",
            input.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            input.Tasks.Count,
            request.Messages.Count);

        var response = await _aiProvider.CompleteAsync(request, cancellationToken);

        var content = response.Content?.Trim();
        if (string.IsNullOrEmpty(content))
        {
            throw new DailyPlanAnswerException();
        }

        return content;
    }
}
