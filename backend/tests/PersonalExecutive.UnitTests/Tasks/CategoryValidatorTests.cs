using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Tasks;

namespace PersonalExecutive.UnitTests.Tasks;

public sealed class CategoryValidatorTests
{
    [Fact]
    public void Name_is_trimmed()
    {
        var input = TaskValidators.ValidateCategoryInput("  Work  ", null);

        Assert.Equal("Work", input.Name);
        Assert.Null(input.Color);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Name_is_required_after_trimming(string? name)
    {
        var exception = Assert.Throws<ValidationException>(() => TaskValidators.ValidateCategoryInput(name, null));

        Assert.Contains("name", exception.Errors.Keys);
    }

    [Fact]
    public void Name_must_be_at_most_50_characters()
    {
        TaskValidators.ValidateCategoryInput(new string('n', 50), null);

        var exception = Assert.Throws<ValidationException>(() => TaskValidators.ValidateCategoryInput(new string('n', 51), null));
        Assert.Contains("name", exception.Errors.Keys);
    }

    [Theory]
    [InlineData("#1A2B3C")]
    [InlineData("#abcdef")]
    [InlineData(null)]
    public void Color_is_null_or_a_hex_color(string? color)
    {
        var input = TaskValidators.ValidateCategoryInput("Work", color);

        Assert.Equal(color, input.Color);
    }

    [Theory]
    [InlineData("red")]
    [InlineData("#12345")]
    [InlineData("#1234567")]
    [InlineData("123456")]
    [InlineData("#GGGGGG")]
    public void Invalid_color_is_a_field_error(string color)
    {
        var exception = Assert.Throws<ValidationException>(() => TaskValidators.ValidateCategoryInput("Work", color));

        Assert.Contains("color", exception.Errors.Keys);
    }

    [Fact]
    public void Name_and_color_errors_are_reported_together()
    {
        var exception = Assert.Throws<ValidationException>(() => TaskValidators.ValidateCategoryInput("   ", "red"));

        Assert.Equal(["color", "name"], exception.Errors.Keys.Order(StringComparer.Ordinal).ToArray());
    }
}
