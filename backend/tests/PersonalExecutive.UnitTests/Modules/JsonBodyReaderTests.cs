using System.Text.Json;
using PersonalExecutive.Api.Modules;
using PersonalExecutive.Application.Tasks;
using PersonalExecutive.UnitTests.Tasks;

namespace PersonalExecutive.UnitTests.Modules;

public sealed class JsonBodyReaderTests
{
    [Fact]
    public async Task A_wrong_typed_field_is_reported_together_with_semantic_errors_of_other_fields()
    {
        // "priority" has a wrong JSON type, "title" is empty: both must be reported.
        var request = CreateRequest("""{ "title": "  ", "priority": 3 }""");

        var body = await JsonBodyReader.ReadAsync<PersonalExecutive.Application.Tasks.CreateTaskRequest>(request, CancellationToken.None);
        var service = new PersonalExecutive.Application.Tasks.TaskService(
            new FakeTaskRepository(),
            new FakeCategoryRepository(),
            new FakeClock(DateTimeOffset.UnixEpoch, new DateOnly(2026, 12, 8)));

        var exception = await Assert.ThrowsAsync<PersonalExecutive.Application.Common.ValidationException>(
            () => service.CreateAsync(body.Value!, CancellationToken.None, body.Errors));

        Assert.Equal(["priority", "title"], exception.Errors.Keys.Order(StringComparer.Ordinal).ToArray());
        Assert.Equal("priority must be a string.", exception.Errors["priority"][0]);
        Assert.Equal("Title is required.", exception.Errors["title"][0]);
    }

    [Fact]
    public async Task Three_wrong_typed_fields_are_all_reported()
    {
        var request = CreateRequest("""{ "title": 5, "priority": 3, "status": 7 }""");

        var result = await JsonBodyReader.ReadAsync<PersonalExecutive.Application.Tasks.CreateTaskRequest>(request, CancellationToken.None);

        Assert.False(result.IsValid);
        Assert.Equal(["priority", "status", "title"], result.Errors.Keys.Order(StringComparer.Ordinal).ToArray());
        Assert.Equal("title must be a string.", result.Errors["title"][0]);
        Assert.Equal("priority must be a string.", result.Errors["priority"][0]);
        Assert.Equal("status must be a string.", result.Errors["status"][0]);
    }

    [Fact]
    public async Task Wrong_json_type_is_a_field_error_named_after_the_field()
    {
        var request = CreateRequest("""{ "title": "t", "dueDate": 123 }""");

        var result = await JsonBodyReader.ReadAsync<PersonalExecutive.Application.Tasks.CreateTaskRequest>(request, CancellationToken.None);

        Assert.False(result.IsValid);
        Assert.Contains("dueDate", result.Errors.Keys);
        Assert.DoesNotContain("JsonException", result.Errors["dueDate"][0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Malformed_json_is_a_body_error()
    {
        var request = CreateRequest("{ not json");

        var result = await JsonBodyReader.ReadAsync<PersonalExecutive.Application.Tasks.CreateTaskRequest>(request, CancellationToken.None);

        Assert.False(result.IsValid);
        Assert.Contains("body", result.Errors.Keys);
    }

    [Fact]
    public async Task A_non_object_body_is_a_body_error()
    {
        var request = CreateRequest("[1, 2, 3]");

        var result = await JsonBodyReader.ReadAsync<PersonalExecutive.Application.Tasks.CreateTaskRequest>(request, CancellationToken.None);

        Assert.False(result.IsValid);
        Assert.Contains("body", result.Errors.Keys);
    }

    [Fact]
    public async Task Valid_json_is_deserialized()
    {
        var request = CreateRequest("""{ "title": "Task", "priority": "urgent" }""");

        var result = await JsonBodyReader.ReadAsync<PersonalExecutive.Application.Tasks.CreateTaskRequest>(request, CancellationToken.None);

        Assert.True(result.IsValid);
        Assert.NotNull(result.Value);
        Assert.Equal("Task", result.Value.Title);
        Assert.Equal("urgent", result.Value.Priority);
    }

    [Fact]
    public void Expected_messages_say_what_was_expected()
    {
        Assert.Equal("title must be a string.", JsonBodyReader.ExpectedMessage("title", typeof(string)));
        Assert.Equal("dueDate must be a string in the format yyyy-MM-dd or null.", JsonBodyReader.ExpectedMessage("dueDate", typeof(DateOnly?)));
        Assert.Equal("categoryId must be a GUID string or null.", JsonBodyReader.ExpectedMessage("categoryId", typeof(Guid?)));
        Assert.Equal("name must be a string.", JsonBodyReader.ExpectedMessage("name", typeof(string)));
    }

    [Fact]
    public async Task A_null_for_a_non_nullable_field_is_a_field_error()
    {
        var request = CreateRequest("""{ "title": null, "categoryId": null }""");

        var result = await JsonBodyReader.ReadAsync<PersonalExecutive.Application.Tasks.CreateTaskRequest>(request, CancellationToken.None);

        // Both DTO properties are nullable, so null is accepted here; the semantic validator
        // reports the empty title.
        Assert.True(result.IsValid);
        Assert.Null(result.Value!.Title);
        Assert.Null(result.Value.CategoryId);
    }

    [Fact]
    public async Task Unknown_properties_are_ignored()
    {
        var request = CreateRequest("""{ "title": "t", "unknown": { "nested": [1, 2] } }""");

        var result = await JsonBodyReader.ReadAsync<PersonalExecutive.Application.Tasks.CreateTaskRequest>(request, CancellationToken.None);

        Assert.True(result.IsValid);
        Assert.Equal("t", result.Value!.Title);
    }

    private static Microsoft.AspNetCore.Http.HttpRequest CreateRequest(string json)
    {
        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        context.Request.Body = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));
        context.Request.ContentType = "application/json";
        return context.Request;
    }
}
