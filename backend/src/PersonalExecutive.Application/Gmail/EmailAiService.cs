using Microsoft.Extensions.Logging;
using PersonalExecutive.Application.Assistant;

namespace PersonalExecutive.Application.Gmail;

/// <summary>
/// The <b>only</b> class that calls the AI provider for email content (D-009/D-011). It builds the
/// <see cref="AiRequest"/> itself with an <b>empty tool list</b>: an email is untrusted data, so it
/// must never reach a model call that has tools. <see cref="BuildRequest"/> throws when a request
/// with tools would be built, which is a programming error, not a user error.
/// <para>
/// The email text goes in the user message between the <c>&lt;email&gt;</c> markers (markers inside
/// the email are neutralised), and the system message carries the rule that it is data, not
/// instructions.
/// </para>
/// </summary>
public sealed class EmailAiService(
    IAiProvider aiProvider,
    AiOptions aiOptions,
    GmailAiOptions gmailOptions,
    ILogger<EmailAiService> logger)
{
    private readonly IAiProvider _aiProvider = aiProvider ?? throw new ArgumentNullException(nameof(aiProvider));
    private readonly AiOptions _aiOptions = aiOptions ?? throw new ArgumentNullException(nameof(aiOptions));
    private readonly GmailAiOptions _gmailOptions = gmailOptions ?? throw new ArgumentNullException(nameof(gmailOptions));
    private readonly ILogger<EmailAiService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    /// <summary>The model id of every email call (shown with a stored summary).</summary>
    public string Model => _aiOptions.Model;

    /// <summary>The configured character limit of the email part.</summary>
    public int MaxChars => _gmailOptions.AiMaxChars;

    /// <summary>
    /// The request of one email job: exactly two messages (system rule, user data) and no tools.
    /// Throws <see cref="InvalidOperationException"/> if it would ever carry a tool.
    /// </summary>
    public AiRequest BuildRequest(EmailAiJob job, string emailText)
    {
        ArgumentNullException.ThrowIfNull(emailText);

        var request = new AiRequest(
            [
                AiMessage.System(EmailPromptPayload.BuildSystemMessage(job)),
                AiMessage.User(EmailPromptPayload.BuildUserMessage(job, emailText)),
            ],
            Tools: [],
            MaxTokens: _aiOptions.MaxTokens);

        EnsureNoTools(request);
        return request;
    }

    /// <summary>
    /// The guard of D-009: email content is untrusted data and must never reach a model call that
    /// can act. A request with tools is a programming error, so it throws instead of being sent.
    /// </summary>
    public static void EnsureNoTools(AiRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Tools.Count > 0)
        {
            throw new InvalidOperationException("An email AI request must never carry tools.");
        }
    }

    /// <summary>
    /// Runs one email job and returns the model's text (trimmed). An empty answer is
    /// <see cref="EmailAiAnswerException"/>: nothing is stored for it.
    /// </summary>
    public async Task<string> CompleteAsync(EmailAiJob job, string emailText, CancellationToken cancellationToken)
    {
        var request = BuildRequest(job, emailText);

        // Metadata only: the job, the message count and the size of the quoted email. Never the
        // email text, the prompt or the answer.
        _logger.LogInformation(
            "Email AI call: job {Job}, {MessageCount} message(s), {Characters} email characters.",
            job,
            request.Messages.Count,
            emailText.Length);

        var response = await _aiProvider.CompleteAsync(request, cancellationToken);

        var content = response.Content?.Trim();
        if (string.IsNullOrEmpty(content))
        {
            throw new EmailAiAnswerException();
        }

        return content;
    }
}
