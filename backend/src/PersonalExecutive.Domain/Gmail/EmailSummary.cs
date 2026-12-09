namespace PersonalExecutive.Domain.Gmail;

/// <summary>The kinds of email an AI summary can be stored for (stored as a string).</summary>
public static class EmailSummaryKinds
{
    public const string Message = "message";

    public const string Thread = "thread";
}

/// <summary>
/// One stored AI summary of a Gmail message or thread. Bodies are fetched on demand and never
/// stored (D-009); the summary is the AI text the user asked for, with the model that wrote it.
/// The Gmail id is an opaque id, never a subject or an address.
/// </summary>
public sealed class EmailSummary
{
    public Guid Id { get; set; }

    /// <summary>The Gmail message or thread id (1..64 letters and digits).</summary>
    public string GmailId { get; set; } = string.Empty;

    /// <summary><see cref="EmailSummaryKinds.Message"/> or <see cref="EmailSummaryKinds.Thread"/>.</summary>
    public string Kind { get; set; } = EmailSummaryKinds.Message;

    /// <summary>The AI summary text.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>The model id that produced the summary.</summary>
    public string Model { get; set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; set; }
}
