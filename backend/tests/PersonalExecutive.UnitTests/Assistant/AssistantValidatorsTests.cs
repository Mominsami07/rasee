using PersonalExecutive.Application.Assistant;
using PersonalExecutive.Application.Common;

namespace PersonalExecutive.UnitTests.Assistant;

/// <summary>Validation of the assistant request bodies: every error at once, type errors merged.</summary>
public sealed class AssistantValidatorsTests
{
    [Fact]
    public void Empty_or_whitespace_content_is_required()
    {
        var exception = Assert.Throws<ValidationException>(() => AssistantValidators.ValidateMessageContent("   "));

        Assert.Equal(["content"], exception.Errors.Keys);
        Assert.Equal("Message content is required.", exception.Errors["content"][0]);
    }

    [Fact]
    public void Content_longer_than_the_limit_is_rejected()
    {
        var tooLong = new string('a', AssistantValidators.MessageMaxLength + 1);

        var exception = Assert.Throws<ValidationException>(() => AssistantValidators.ValidateMessageContent(tooLong));

        Assert.Contains("at most 8000 characters", exception.Errors["content"][0], StringComparison.Ordinal);
    }

    [Fact]
    public void Content_of_exactly_the_limit_is_accepted_and_trimmed()
    {
        var atLimit = new string('a', AssistantValidators.MessageMaxLength);

        Assert.Equal(atLimit, AssistantValidators.ValidateMessageContent(atLimit));
        Assert.Equal("hello", AssistantValidators.ValidateMessageContent("  hello  "));
    }

    [Fact]
    public void A_json_type_error_and_the_semantic_error_are_reported_together()
    {
        var bindingErrors = new Dictionary<string, string[]> { ["content"] = ["content must be a string."] };

        var exception = Assert.Throws<ValidationException>(
            () => AssistantValidators.ValidateMessageContent(null, bindingErrors));

        // The type error wins for the same field: it is reported once, never twice.
        Assert.Single(exception.Errors["content"]);
        Assert.Equal("content must be a string.", exception.Errors["content"][0]);
    }

    [Fact]
    public void A_binding_error_of_another_field_is_kept_beside_the_semantic_content_error()
    {
        var bindingErrors = new Dictionary<string, string[]> { ["title"] = ["title must be a string."] };

        var exception = Assert.Throws<ValidationException>(
            () => AssistantValidators.ValidateMessageContent("   ", bindingErrors));

        Assert.Equal(["content", "title"], exception.Errors.Keys.Order(StringComparer.Ordinal).ToArray());
        Assert.Equal("Message content is required.", exception.Errors["content"][0]);
        Assert.Equal("title must be a string.", exception.Errors["title"][0]);
    }

    [Fact]
    public void A_conversation_title_is_optional_trimmed_and_capped()
    {
        Assert.Null(AssistantValidators.ValidateConversationTitle(null));
        Assert.Null(AssistantValidators.ValidateConversationTitle("   "));
        Assert.Equal("Planning", AssistantValidators.ValidateConversationTitle("  Planning "));

        var exception = Assert.Throws<ValidationException>(
            () => AssistantValidators.ValidateConversationTitle(new string('t', AssistantValidators.TitleMaxLength + 1)));

        Assert.Contains("title", exception.Errors.Keys);
    }
}
