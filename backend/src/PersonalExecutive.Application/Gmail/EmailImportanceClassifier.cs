namespace PersonalExecutive.Application.Gmail;

/// <summary>
/// Classifies a message's importance <b>locally</b> from its Gmail labels (D-009: no AI call, no
/// network). Rules, in order:
/// <list type="bullet">
/// <item><c>high</c> when STARRED or IMPORTANT;</item>
/// <item><c>low</c> when CATEGORY_PROMOTIONS, CATEGORY_SOCIAL or CATEGORY_FORUMS (unless a high
/// rule fired);</item>
/// <item><c>normal</c> otherwise.</item>
/// </list>
/// UNREAD never changes the level; it only adds the reason <c>unread</c>. Every rule that fired
/// contributes a reason, so a starred promotion is <c>high</c> with both reasons.
/// </summary>
public static class EmailImportanceClassifier
{
    public const string StarredLabel = "STARRED";

    public const string ImportantLabel = "IMPORTANT";

    public const string UnreadLabel = "UNREAD";

    public const string PromotionsLabel = "CATEGORY_PROMOTIONS";

    public const string SocialLabel = "CATEGORY_SOCIAL";

    public const string ForumsLabel = "CATEGORY_FORUMS";

    // Short reason codes (stable: the UI may show them).
    public const string ReasonStarred = "starred";

    public const string ReasonImportantLabel = "important_label";

    public const string ReasonUnread = "unread";

    public const string ReasonPromotions = "promotions";

    public const string ReasonSocial = "social";

    public const string ReasonForums = "forums";

    public static GmailImportance Classify(IEnumerable<string>? labels)
    {
        var set = new HashSet<string>(labels ?? [], StringComparer.Ordinal);
        var reasons = new List<string>();

        var starred = set.Contains(StarredLabel);
        var important = set.Contains(ImportantLabel);
        if (starred)
        {
            reasons.Add(ReasonStarred);
        }

        if (important)
        {
            reasons.Add(ReasonImportantLabel);
        }

        // Low signals are collected even when the message is high, so the reasons stay complete.
        var low = false;
        if (set.Contains(PromotionsLabel))
        {
            reasons.Add(ReasonPromotions);
            low = true;
        }

        if (set.Contains(SocialLabel))
        {
            reasons.Add(ReasonSocial);
            low = true;
        }

        if (set.Contains(ForumsLabel))
        {
            reasons.Add(ReasonForums);
            low = true;
        }

        if (set.Contains(UnreadLabel))
        {
            reasons.Add(ReasonUnread);
        }

        var level = starred || important
            ? GmailImportanceLevels.High
            : low
                ? GmailImportanceLevels.Low
                : GmailImportanceLevels.Normal;

        return new GmailImportance(level, reasons);
    }

    /// <summary>True when the message carries Gmail's UNREAD label.</summary>
    public static bool IsUnread(IEnumerable<string>? labels) =>
        labels?.Contains(UnreadLabel, StringComparer.Ordinal) ?? false;
}
