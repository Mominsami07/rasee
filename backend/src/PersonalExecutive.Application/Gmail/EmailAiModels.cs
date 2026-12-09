namespace PersonalExecutive.Application.Gmail;

/// <summary>The three email AI jobs. Each one has its own system instruction.</summary>
public enum EmailAiJob
{
    /// <summary>Summarize one message or thread.</summary>
    Summary,

    /// <summary>Propose action items as strict JSON.</summary>
    ActionItems,

    /// <summary>Suggest the body of a reply draft.</summary>
    ReplyDraft,
}

/// <summary>
/// The model answered with something the app cannot read (empty text, invalid JSON, the wrong
/// shape, too many items, an empty title...). Nothing is stored or created: the API maps it to a
/// 502 problem whose title is <see cref="SafeMessage"/>. It is never a 500 and never a made-up item.
/// </summary>
public sealed class EmailAiAnswerException : Exception
{
    public const string SafeMessage = "The AI answer could not be read";

    public EmailAiAnswerException()
        : base(SafeMessage)
    {
    }
}

/// <summary>A summary the model wrote, with the model id (the provider does not return one).</summary>
public sealed record EmailSummaryResult(string Summary, string Model);

/// <summary>
/// One action item proposed by the model. It is a <b>proposal</b>: no task exists until the user
/// accepts it. <see cref="DueDate"/> is <c>yyyy-MM-dd</c> or null.
/// </summary>
public sealed record ProposedActionItem(string Title, string? DueDate, string? Notes);
