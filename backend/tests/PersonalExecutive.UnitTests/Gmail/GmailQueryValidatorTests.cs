using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Gmail;

namespace PersonalExecutive.UnitTests.Gmail;

/// <summary>
/// The Gmail list query validation: defaults, each rule, and several bad fields in one request all
/// reported at once.
/// </summary>
public sealed class GmailQueryValidatorTests
{
    [Fact]
    public void Missing_values_use_the_defaults()
    {
        var query = GmailQueryValidator.Validate(null, null, null, null);

        Assert.Null(query.Query);
        Assert.Equal(GmailLabels.Inbox, query.Label);
        Assert.Equal(25, query.MaxResults);
        Assert.Null(query.PageToken);
    }

    [Fact]
    public void Valid_values_are_parsed_and_trimmed()
    {
        var query = GmailQueryValidator.Validate("  from:jane  ", "STARRED", "50", "tok-1");

        Assert.Equal("from:jane", query.Query);
        Assert.Equal("STARRED", query.Label);
        Assert.Equal(50, query.MaxResults);
        Assert.Equal("tok-1", query.PageToken);
    }

    [Fact]
    public void An_unknown_label_is_a_field_error()
    {
        var exception = Assert.Throws<ValidationException>(() => GmailQueryValidator.Validate(null, "ARCHIVE", null, null));

        Assert.Contains("label", exception.Errors.Keys);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("51")]
    [InlineData("abc")]
    public void An_out_of_range_or_non_numeric_max_is_a_field_error(string max)
    {
        var exception = Assert.Throws<ValidationException>(() => GmailQueryValidator.Validate(null, null, max, null));

        Assert.Contains("max", exception.Errors.Keys);
    }

    [Fact]
    public void A_too_long_search_is_a_field_error()
    {
        var exception = Assert.Throws<ValidationException>(() =>
            GmailQueryValidator.Validate(new string('q', 501), null, null, null));

        Assert.Contains("q", exception.Errors.Keys);
    }

    [Fact]
    public void A_too_long_page_token_is_a_field_error()
    {
        var exception = Assert.Throws<ValidationException>(() =>
            GmailQueryValidator.Validate(null, null, null, new string('t', 513)));

        Assert.Contains("pageToken", exception.Errors.Keys);
    }

    [Fact]
    public void Several_bad_fields_are_reported_together()
    {
        var exception = Assert.Throws<ValidationException>(() =>
            GmailQueryValidator.Validate(new string('q', 501), "NOPE", "999", new string('t', 513)));

        Assert.Equal(4, exception.Errors.Count);
        Assert.Contains("q", exception.Errors.Keys);
        Assert.Contains("label", exception.Errors.Keys);
        Assert.Contains("max", exception.Errors.Keys);
        Assert.Contains("pageToken", exception.Errors.Keys);
    }
}
