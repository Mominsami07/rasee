using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Domain.Tasks;

namespace PersonalExecutive.UnitTests.Tasks;

public sealed class TaskValidatorTests
{
    private static ValidationException Validate(
        string? title = "Write the report",
        string? description = null,
        string? status = null,
        string? priority = null,
        string? dueDate = null,
        Guid? categoryId = null,
        bool categoryExists = true) =>
        Assert.Throws<ValidationException>(() =>
            TaskValidators.ValidateTaskInput(title, description, status, priority, dueDate, categoryId, categoryExists));

    [Fact]
    public void Valid_input_is_trimmed_and_defaults_are_applied()
    {
        var input = TaskValidators.ValidateTaskInput("  Buy milk  ", "  ", null, null, null, null);

        Assert.Equal("Buy milk", input.Title);
        Assert.Null(input.Description);
        Assert.Equal(TaskStatus.Todo, input.Status);
        Assert.Equal(TaskPriority.Medium, input.Priority);
        Assert.Null(input.DueDate);
        Assert.Null(input.CategoryId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Title_is_required_after_trimming(string? title)
    {
        var exception = Validate(title: title);

        Assert.Contains("title", exception.Errors.Keys);
    }

    [Fact]
    public void Title_must_be_at_most_200_characters()
    {
        var input = TaskValidators.ValidateTaskInput(new string('a', 200), null, null, null, null, null);
        Assert.Equal(200, input.Title.Length);

        var exception = Validate(title: new string('a', 201));
        Assert.Contains("title", exception.Errors.Keys);
    }

    [Fact]
    public void Description_must_be_at_most_4000_characters()
    {
        TaskValidators.ValidateTaskInput("t", new string('d', 4000), null, null, null, null);

        var exception = Validate(description: new string('d', 4001));
        Assert.Contains("description", exception.Errors.Keys);
    }

    [Theory]
    [InlineData("todo", TaskStatus.Todo)]
    [InlineData("InProgress", TaskStatus.InProgress)]
    [InlineData("DONE", TaskStatus.Done)]
    [InlineData("cancelled", TaskStatus.Cancelled)]
    public void Status_is_case_insensitive(string raw, TaskStatus expected)
    {
        var input = TaskValidators.ValidateTaskInput("t", null, raw, null, null, null);

        Assert.Equal(expected, input.Status);
    }

    [Theory]
    [InlineData("low", TaskPriority.Low)]
    [InlineData("URGENT", TaskPriority.Urgent)]
    public void Priority_is_case_insensitive(string raw, TaskPriority expected)
    {
        var input = TaskValidators.ValidateTaskInput("t", null, null, raw, null, null);

        Assert.Equal(expected, input.Priority);
    }

    [Theory]
    [InlineData("nope")]
    [InlineData("2")]
    [InlineData("99")]
    public void Unknown_status_is_a_field_error_listing_allowed_values(string raw)
    {
        var exception = Validate(status: raw);

        var message = Assert.Single(exception.Errors["status"]);
        Assert.Contains("todo, inProgress, done, cancelled", message, StringComparison.Ordinal);
    }

    [Fact]
    public void Unknown_priority_is_a_field_error_listing_allowed_values()
    {
        var exception = Validate(priority: "nope");

        var message = Assert.Single(exception.Errors["priority"]);
        Assert.Contains("low, medium, high, urgent", message, StringComparison.Ordinal);
    }

    [Fact]
    public void Due_date_must_be_a_valid_date()
    {
        var input = TaskValidators.ValidateTaskInput("t", null, null, null, "2026-12-08", null);
        Assert.Equal(new DateOnly(2026, 12, 8), input.DueDate);

        foreach (var bad in new[] { "x", "2026-13-01", "2026-02-30", "08/12/2026" })
        {
            var exception = Validate(dueDate: bad);
            Assert.Contains("dueDate", exception.Errors.Keys);
        }
    }

    [Fact]
    public void A_missing_category_is_a_field_error_on_categoryId_not_an_exception_elsewhere()
    {
        var exception = Validate(categoryId: Guid.NewGuid(), categoryExists: false);

        Assert.Equal(["categoryId"], exception.Errors.Keys);
    }

    [Fact]
    public void All_errors_are_reported_at_once()
    {
        var exception = Validate(
            title: "   ",
            description: new string('d', 4001),
            status: "nope",
            priority: "nope",
            dueDate: "x",
            categoryId: Guid.NewGuid(),
            categoryExists: false);

        Assert.Equal(
            ["categoryId", "description", "dueDate", "priority", "status", "title"],
            exception.Errors.Keys.Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(6, exception.Errors.Count);
    }

    [Fact]
    public void Status_change_requires_a_known_status()
    {
        Assert.Equal(TaskStatus.Done, TaskValidators.ValidateStatusChange("done"));

        var missing = Assert.Throws<ValidationException>(() => TaskValidators.ValidateStatusChange(null));
        Assert.Contains("status", missing.Errors.Keys);

        var unknown = Assert.Throws<ValidationException>(() => TaskValidators.ValidateStatusChange("nope"));
        Assert.Contains("status", unknown.Errors.Keys);
    }
}
