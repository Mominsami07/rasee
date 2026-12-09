namespace PersonalExecutive.Application.Gmail;

/// <summary>
/// The Gmail settings the Application layer needs, bound from <c>Gmail:*</c> in the API project.
/// <see cref="AiMaxChars"/> is the hard limit of one email (or thread) part sent to the AI provider:
/// D-009 asks for data minimisation, so a huge email is truncated instead of being sent whole.
/// </summary>
public sealed class GmailAiOptions
{
    public const string SectionName = "Gmail";

    public const int DefaultAiMaxChars = 12_000;

    public const int MinAiMaxChars = 1_000;

    public const int MaxAiMaxChars = 50_000;

    /// <summary>Maximum characters of the email part of one AI request (default 12,000).</summary>
    public int AiMaxChars { get; set; } = DefaultAiMaxChars;
}
