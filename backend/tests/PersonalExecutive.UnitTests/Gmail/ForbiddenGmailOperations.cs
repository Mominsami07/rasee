using System.Text.RegularExpressions;

namespace PersonalExecutive.UnitTests.Gmail;

/// <summary>
/// The single source of the Gmail operations this project must never call (D-009): the
/// <c>gmail.compose</c> scope permits sending, so the code is the only guard. S3-03 (drafts) and
/// later Gmail work reuse this list; extend it there, never inline a new pattern in a test.
/// </summary>
internal static class ForbiddenGmailOperations
{
    /// <summary>
    /// The forbidden Gmail REST paths or method names: sending, modifying, trashing and batch
    /// operations. Matched case-insensitively anywhere in a C# file.
    /// </summary>
    public static IReadOnlyList<string> Paths { get; } =
    [
        "/send",
        "drafts/send",
        "messages/send",
        "/trash",
        "/untrash",
        "/modify",
        "batchModify",
        "batchDelete",
    ];

    /// <summary>
    /// An HTTP DELETE aimed at Gmail: <c>HttpMethod.Delete</c> in a file that mentions Gmail
    /// (the base URL or the Gmail client). Other modules may delete their own resources.
    /// </summary>
    public static string HttpDeletePattern { get; } = @"HttpMethod\.Delete|RequestMessage\(\s*HttpMethod\.Delete";

    /// <summary>True when the text contains a forbidden path or method.</summary>
    public static bool ContainsForbiddenPath(string text) =>
        text is not null && Paths.Any(path => text.Contains(path, StringComparison.OrdinalIgnoreCase));

    /// <summary>True when the text sends an HTTP DELETE (only relevant for Gmail code).</summary>
    public static bool ContainsHttpDelete(string text) =>
        text is not null && Regex.IsMatch(text, HttpDeletePattern, RegexOptions.CultureInvariant);

    /// <summary>True when the text is Gmail code (so an HTTP DELETE there would hit Gmail).</summary>
    public static bool MentionsGmail(string text) =>
        text is not null
        && (text.Contains("gmail", StringComparison.OrdinalIgnoreCase)
            || text.Contains("GmailBaseUrl", StringComparison.Ordinal));

    /// <summary>
    /// The first forbidden path found in a file's text, or null. Used by the guard test (and by
    /// the self-check on an in-memory sample).
    /// </summary>
    public static string? FirstViolation(string text)
    {
        foreach (var path in Paths)
        {
            if (text.Contains(path, StringComparison.OrdinalIgnoreCase))
            {
                return path;
            }
        }

        return MentionsGmail(text) && ContainsHttpDelete(text) ? HttpDeletePattern : null;
    }
}
