using PersonalExecutive.Application.Gmail;

namespace PersonalExecutive.UnitTests.Gmail;

/// <summary>
/// The local importance rules: STARRED or IMPORTANT is high, a category is low unless a high rule
/// fired, UNREAD only adds a reason, and every rule that fired contributes one.
/// </summary>
public sealed class EmailImportanceClassifierTests
{
    [Fact]
    public void A_plain_message_is_normal_without_reasons()
    {
        var importance = EmailImportanceClassifier.Classify(["INBOX"]);

        Assert.Equal(GmailImportanceLevels.Normal, importance.Level);
        Assert.Empty(importance.Reasons);
    }

    [Theory]
    [InlineData("STARRED", "starred")]
    [InlineData("IMPORTANT", "important_label")]
    public void Starred_or_important_is_high(string label, string reason)
    {
        var importance = EmailImportanceClassifier.Classify(["INBOX", label]);

        Assert.Equal(GmailImportanceLevels.High, importance.Level);
        Assert.Equal([reason], importance.Reasons);
    }

    [Theory]
    [InlineData("CATEGORY_PROMOTIONS", "promotions")]
    [InlineData("CATEGORY_SOCIAL", "social")]
    [InlineData("CATEGORY_FORUMS", "forums")]
    public void A_low_category_is_low(string label, string reason)
    {
        var importance = EmailImportanceClassifier.Classify(["INBOX", label]);

        Assert.Equal(GmailImportanceLevels.Low, importance.Level);
        Assert.Equal([reason], importance.Reasons);
    }

    [Fact]
    public void Unread_does_not_change_the_level_but_adds_a_reason()
    {
        var importance = EmailImportanceClassifier.Classify(["INBOX", "UNREAD"]);

        Assert.Equal(GmailImportanceLevels.Normal, importance.Level);
        Assert.Equal(["unread"], importance.Reasons);
    }

    [Fact]
    public void A_starred_promotion_stays_high_with_both_reasons()
    {
        var importance = EmailImportanceClassifier.Classify(["INBOX", "STARRED", "CATEGORY_PROMOTIONS", "UNREAD"]);

        Assert.Equal(GmailImportanceLevels.High, importance.Level);
        Assert.Equal(["starred", "promotions", "unread"], importance.Reasons);
    }

    [Fact]
    public void An_important_starred_social_message_is_high_and_lists_every_rule()
    {
        var importance = EmailImportanceClassifier.Classify(["IMPORTANT", "STARRED", "CATEGORY_SOCIAL", "CATEGORY_FORUMS"]);

        Assert.Equal(GmailImportanceLevels.High, importance.Level);
        Assert.Equal(["starred", "important_label", "social", "forums"], importance.Reasons);
    }

    [Fact]
    public void No_labels_is_normal()
    {
        Assert.Equal(GmailImportanceLevels.Normal, EmailImportanceClassifier.Classify(null).Level);
        Assert.Equal(GmailImportanceLevels.Normal, EmailImportanceClassifier.Classify([]).Level);
    }

    [Fact]
    public void Unread_is_detected_from_the_label()
    {
        Assert.True(EmailImportanceClassifier.IsUnread(["UNREAD"]));
        Assert.False(EmailImportanceClassifier.IsUnread(["INBOX"]));
    }
}
