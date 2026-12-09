using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using PersonalExecutive.IntegrationTests.Infrastructure;

namespace PersonalExecutive.IntegrationTests;

/// <summary>
/// End-to-end tests for the Tasks module through the HTTP API against a throwaway database
/// (the existing <see cref="TestDatabase"/> pattern; they skip without
/// <c>TEST_DATABASE_CONNECTION</c>).
/// </summary>
public sealed class TasksApiTests
{
    private static async Task<(TestDatabase Database, ApiFactory Factory, HttpClient Client)> CreateAsync()
    {
        var database = await TestDatabase.CreateAsync();
        var factory = new ApiFactory(database.ConnectionString, migrateOnStartup: true);
        var client = factory.CreateClient();
        return (database, factory, client);
    }

    private static async Task<JsonElement> SendJsonAsync(
        HttpClient client,
        HttpMethod method,
        string path,
        string? json = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        var content = await response.Content.ReadAsStringAsync();
        return content.Length == 0 ? default : JsonDocument.Parse(content).RootElement.Clone();
    }

    private static async Task<JsonElement> CreateTaskAsync(HttpClient client, string json)
    {
        using var response = await client.PostAsync("/api/tasks", new StringContent(json, Encoding.UTF8, "application/json"));
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
    }

    private static async Task<JsonElement> CreateCategoryAsync(HttpClient client, string name)
    {
        return await SendJsonAsync(client, HttpMethod.Post, "/api/categories", $$"""{ "name": "{{name}}" }""");
    }

    [DatabaseFact]
    public async Task Task_crud_round_trip_and_404s()
    {
        var (database, factory, client) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            var created = await CreateTaskAsync(client, """{ "title": "Write report", "priority": "high", "dueDate": "2026-12-31" }""");
            var id = created.GetProperty("id").GetGuid();
            Assert.Equal("Write report", created.GetProperty("title").GetString());
            Assert.Equal("high", created.GetProperty("priority").GetString());
            Assert.Equal("todo", created.GetProperty("status").GetString());
            Assert.Equal("2026-12-31", created.GetProperty("dueDate").GetString());

            // Read back through a new request (data is persisted).
            var fetched = await SendJsonAsync(client, HttpMethod.Get, $"/api/tasks/{id}");
            Assert.Equal(id, fetched.GetProperty("id").GetGuid());
            Assert.Equal("Write report", fetched.GetProperty("title").GetString());

            // Full update.
            var updated = await SendJsonAsync(
                client,
                HttpMethod.Put,
                $"/api/tasks/{id}",
                """{ "title": "Write final report", "description": "Details", "status": "inProgress", "priority": "urgent", "dueDate": "2027-01-15" }""");
            Assert.Equal("Write final report", updated.GetProperty("title").GetString());
            Assert.Equal("inProgress", updated.GetProperty("status").GetString());
            Assert.Equal("Details", updated.GetProperty("description").GetString());

            // Status change sets CompletedAt for done and clears it otherwise.
            var done = await SendJsonAsync(client, HttpMethod.Patch, $"/api/tasks/{id}/status", """{ "status": "done" }""");
            Assert.Equal("done", done.GetProperty("status").GetString());
            Assert.NotEqual(JsonValueKind.Null, done.GetProperty("completedAtUtc").ValueKind);

            var reopened = await SendJsonAsync(client, HttpMethod.Patch, $"/api/tasks/{id}/status", """{ "status": "todo" }""");
            Assert.Equal(JsonValueKind.Null, reopened.GetProperty("completedAtUtc").ValueKind);

            // Delete, then everything is 404.
            using (var deleted = await client.DeleteAsync($"/api/tasks/{id}"))
            {
                Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
            }

            using (var missing = await client.GetAsync($"/api/tasks/{id}"))
            {
                Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
                Assert.Equal("application/problem+json", missing.Content.Headers.ContentType?.MediaType);
            }

            using (var missingPut = await client.PutAsync($"/api/tasks/{id}", JsonContent.Create(new { title = "x" })))
            {
                Assert.Equal(HttpStatusCode.NotFound, missingPut.StatusCode);
            }

            using (var missingPatch = await client.PatchAsync($"/api/tasks/{id}/status", JsonContent.Create(new { status = "done" })))
            {
                Assert.Equal(HttpStatusCode.NotFound, missingPatch.StatusCode);
            }

            using (var missingDelete = await client.DeleteAsync($"/api/tasks/{id}"))
            {
                Assert.Equal(HttpStatusCode.NotFound, missingDelete.StatusCode);
            }
        }
    }

    [DatabaseFact]
    public async Task Create_returns_201_with_a_location_header()
    {
        var (database, factory, client) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            using var response = await client.PostAsync(
                "/api/tasks",
                new StringContent("""{ "title": "Task" }""", Encoding.UTF8, "application/json"));

            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            var location = response.Headers.Location?.ToString();
            var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
            Assert.Equal($"/api/tasks/{body.GetProperty("id").GetGuid()}", location);
        }
    }

    [DatabaseFact]
    public async Task Validation_returns_400_with_all_field_errors()
    {
        var (database, factory, client) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            using var response = await client.PostAsync(
                "/api/tasks",
                new StringContent(
                    """{ "title": "  ", "status": "nope", "priority": "nope", "dueDate": "x", "categoryId": "11111111-1111-1111-1111-111111111111" }""",
                    Encoding.UTF8,
                    "application/json"));

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

            var errors = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("errors");
            foreach (var field in new[] { "title", "status", "priority", "dueDate", "categoryId" })
            {
                Assert.True(errors.TryGetProperty(field, out _), $"missing error for {field}");
            }
        }
    }

    [DatabaseFact]
    public async Task Wrong_types_and_semantic_errors_are_reported_together_for_tasks_categories_and_status()
    {
        var (database, factory, client) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            // Tasks POST: three wrong-typed fields -> three errors.
            using (var response = await client.PostAsync(
                "/api/tasks",
                new StringContent("""{ "title": 5, "priority": 3, "status": 7 }""", Encoding.UTF8, "application/json")))
            {
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
                var errors = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("errors");
                Assert.Equal(["priority", "status", "title"], errors.EnumerateObject().Select(e => e.Name).Order(StringComparer.Ordinal).ToArray());
            }

            // Tasks POST: one wrong-typed field plus an empty title -> both errors.
            using (var response = await client.PostAsync(
                "/api/tasks",
                new StringContent("""{ "title": "  ", "priority": 3 }""", Encoding.UTF8, "application/json")))
            {
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                var errors = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("errors");
                Assert.Equal("priority must be a string.", errors.GetProperty("priority")[0].GetString());
                Assert.Equal("Title is required.", errors.GetProperty("title")[0].GetString());
            }

            // Tasks PUT: same merge.
            var created = await CreateTaskAsync(client, """{ "title": "Task" }""");
            using (var response = await client.PutAsync(
                $"/api/tasks/{created.GetProperty("id").GetGuid()}",
                new StringContent("""{ "title": "", "dueDate": 123 }""", Encoding.UTF8, "application/json")))
            {
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                var errors = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("errors");
                Assert.Equal(["dueDate", "title"], errors.EnumerateObject().Select(e => e.Name).Order(StringComparer.Ordinal).ToArray());
            }

            // PATCH status: wrong type plus an unknown value are both reported.
            using (var response = await client.PatchAsync(
                $"/api/tasks/{created.GetProperty("id").GetGuid()}/status",
                new StringContent("""{ "status": 7 }""", Encoding.UTF8, "application/json")))
            {
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                var errors = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("errors");
                Assert.Equal("status must be a string.", errors.GetProperty("status")[0].GetString());
            }

            using (var response = await client.PatchAsync(
                $"/api/tasks/{created.GetProperty("id").GetGuid()}/status",
                new StringContent("""{ "status": "nope" }""", Encoding.UTF8, "application/json")))
            {
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                var errors = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("errors");
                Assert.Contains("Allowed values", errors.GetProperty("status")[0].GetString()!, StringComparison.Ordinal);
            }

            // Categories POST: wrong type plus an invalid color.
            using (var response = await client.PostAsync(
                "/api/categories",
                new StringContent("""{ "name": 5, "color": "red" }""", Encoding.UTF8, "application/json")))
            {
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                var errors = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("errors");
                Assert.Equal(["color", "name"], errors.EnumerateObject().Select(e => e.Name).Order(StringComparer.Ordinal).ToArray());
                Assert.Equal("name must be a string.", errors.GetProperty("name")[0].GetString());
                Assert.Equal("Color must be a hex color like #1A2B3C.", errors.GetProperty("color")[0].GetString());
            }

            // Categories PUT: wrong type plus an empty name.
            var category = await CreateCategoryAsync(client, "Work");
            using (var response = await client.PutAsync(
                $"/api/categories/{category.GetProperty("id").GetGuid()}",
                new StringContent("""{ "name": " ", "color": 5 }""", Encoding.UTF8, "application/json")))
            {
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                var errors = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("errors");
                Assert.Equal(["color", "name"], errors.EnumerateObject().Select(e => e.Name).Order(StringComparer.Ordinal).ToArray());
                Assert.Equal("Name is required.", errors.GetProperty("name")[0].GetString());
                Assert.Equal("color must be a string.", errors.GetProperty("color")[0].GetString());
            }
        }
    }

    [DatabaseFact]
    public async Task Malformed_json_and_wrong_types_return_400_problem_details_not_500()
    {
        var (database, factory, client) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            using var malformed = await client.PostAsync(
                "/api/tasks",
                new StringContent("{ not json", Encoding.UTF8, "application/json"));
            Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
            Assert.Equal("application/problem+json", malformed.Content.Headers.ContentType?.MediaType);

            using var wrongType = await client.PostAsync(
                "/api/tasks",
                new StringContent("""{ "title": "t", "dueDate": 123 }""", Encoding.UTF8, "application/json"));
            Assert.Equal(HttpStatusCode.BadRequest, wrongType.StatusCode);
            var errors = JsonDocument.Parse(await wrongType.Content.ReadAsStringAsync()).RootElement.GetProperty("errors");
            Assert.True(errors.TryGetProperty("dueDate", out _));
        }
    }

    [DatabaseFact]
    public async Task Filters_work_individually_and_combined()
    {
        var (database, factory, client) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            var work = await CreateCategoryAsync(client, "Work");
            var workId = work.GetProperty("id").GetGuid();

            var a = await CreateTaskAsync(client, $$"""{ "title": "A", "status": "todo", "priority": "high", "dueDate": "2099-12-01", "categoryId": "{{workId}}" }""");
            await CreateTaskAsync(client, """{ "title": "B", "status": "done", "priority": "low", "dueDate": "2099-12-20" }""");
            await CreateTaskAsync(client, """{ "title": "C", "status": "inProgress", "priority": "high", "dueDate": "2099-12-10" }""");

            Assert.Equal(3, (await SendJsonAsync(client, HttpMethod.Get, "/api/tasks")).GetProperty("totalCount").GetInt32());
            Assert.Equal(2, (await SendJsonAsync(client, HttpMethod.Get, "/api/tasks?priority=high")).GetProperty("totalCount").GetInt32());
            Assert.Equal(2, (await SendJsonAsync(client, HttpMethod.Get, "/api/tasks?status=todo,done")).GetProperty("totalCount").GetInt32());
            Assert.Equal(1, (await SendJsonAsync(client, HttpMethod.Get, "/api/tasks?status=inProgress")).GetProperty("totalCount").GetInt32());
            Assert.Equal(1, (await SendJsonAsync(client, HttpMethod.Get, $"/api/tasks?categoryId={workId}")).GetProperty("totalCount").GetInt32());
            Assert.Equal(3, (await SendJsonAsync(client, HttpMethod.Get, "/api/tasks?dueFrom=2099-12-01")).GetProperty("totalCount").GetInt32());
            Assert.Equal(1, (await SendJsonAsync(client, HttpMethod.Get, "/api/tasks?dueTo=2099-12-01")).GetProperty("totalCount").GetInt32());
            Assert.Equal(1, (await SendJsonAsync(client, HttpMethod.Get, "/api/tasks?status=todo&priority=high")).GetProperty("totalCount").GetInt32());

            // overdue=true means due before today and not done/cancelled. The seed dates are in
            // 2026, so depending on "today" they may or may not be overdue: use a clearly past date.
            await CreateTaskAsync(client, """{ "title": "Old", "status": "todo", "dueDate": "2000-01-01" }""");
            await CreateTaskAsync(client, """{ "title": "Old done", "status": "done", "dueDate": "2000-01-01" }""");
            var overdue = await SendJsonAsync(client, HttpMethod.Get, "/api/tasks?overdue=true");
            Assert.Equal(1, overdue.GetProperty("totalCount").GetInt32());
            Assert.Equal("Old", overdue.GetProperty("items")[0].GetProperty("title").GetString());
            Assert.True(overdue.GetProperty("items")[0].GetProperty("isOverdue").GetBoolean());
            Assert.Equal(a.GetProperty("id").GetGuid(), (await SendJsonAsync(client, HttpMethod.Get, $"/api/tasks?search=A")).GetProperty("items")[0].GetProperty("id").GetGuid());
        }
    }

    [DatabaseFact]
    public async Task Search_treats_percent_and_underscore_literally()
    {
        var (database, factory, client) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            await CreateTaskAsync(client, """{ "title": "100% done" }""");
            await CreateTaskAsync(client, """{ "title": "100 done" }""");
            await CreateTaskAsync(client, """{ "title": "snake_case" }""");
            await CreateTaskAsync(client, """{ "title": "snakeXcase" }""");

            Assert.Equal(1, (await SendJsonAsync(client, HttpMethod.Get, "/api/tasks?search=100%25")).GetProperty("totalCount").GetInt32());
            Assert.Equal(2, (await SendJsonAsync(client, HttpMethod.Get, "/api/tasks?search=100")).GetProperty("totalCount").GetInt32());
            Assert.Equal(1, (await SendJsonAsync(client, HttpMethod.Get, "/api/tasks?search=_")).GetProperty("totalCount").GetInt32());
            Assert.Equal(2, (await SendJsonAsync(client, HttpMethod.Get, "/api/tasks?search=snake")).GetProperty("totalCount").GetInt32());
        }
    }

    [DatabaseFact]
    public async Task Search_is_case_insensitive_on_title_and_description()
    {
        var (database, factory, client) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            await CreateTaskAsync(client, """{ "title": "Alpha", "description": "quarterly REPORT" }""");

            Assert.Equal(1, (await SendJsonAsync(client, HttpMethod.Get, "/api/tasks?search=alpha")).GetProperty("totalCount").GetInt32());
            Assert.Equal(1, (await SendJsonAsync(client, HttpMethod.Get, "/api/tasks?search=report")).GetProperty("totalCount").GetInt32());
        }
    }

    [DatabaseFact]
    public async Task Sorting_by_priority_and_status_uses_the_logical_order()
    {
        var (database, factory, client) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            foreach (var priority in new[] { "urgent", "low", "high", "medium" })
            {
                await CreateTaskAsync(client, $$"""{ "title": "{{priority}}", "priority": "{{priority}}" }""");
            }

            foreach (var status in new[] { "cancelled", "todo", "done", "inProgress" })
            {
                await CreateTaskAsync(client, $$"""{ "title": "s-{{status}}", "status": "{{status}}" }""");
            }

            var byPriority = await SendJsonAsync(client, HttpMethod.Get, "/api/tasks?sortBy=priority&sortDir=asc&pageSize=100");
            var priorities = byPriority.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("priority").GetString()).ToArray();
            Assert.Equal(
                new[] { "low", "medium", "high", "urgent" },
                priorities.Where(p => p is not null).Distinct().Take(4).ToArray());

            var byStatus = await SendJsonAsync(client, HttpMethod.Get, "/api/tasks?sortBy=status&sortDir=asc&pageSize=100");
            var statuses = byStatus.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("status").GetString()).ToArray();
            Assert.Equal(
                new[] { "todo", "inProgress", "done", "cancelled" },
                statuses.Where(s => s is not null).Distinct().Take(4).ToArray());

            var descending = await SendJsonAsync(client, HttpMethod.Get, "/api/tasks?sortBy=priority&sortDir=desc&pageSize=100");
            var firstPriority = descending.GetProperty("items")[0].GetProperty("priority").GetString();
            Assert.Equal("urgent", firstPriority);
        }
    }

    [DatabaseFact]
    public async Task Default_sort_puts_due_dates_ascending_with_nulls_last()
    {
        var (database, factory, client) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            await CreateTaskAsync(client, """{ "title": "none" }""");
            await CreateTaskAsync(client, """{ "title": "late", "dueDate": "2030-01-01" }""");
            await CreateTaskAsync(client, """{ "title": "early", "dueDate": "2020-01-01" }""");

            var page = await SendJsonAsync(client, HttpMethod.Get, "/api/tasks");
            var titles = page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("title").GetString()!).ToArray();
            Assert.Equal(["early", "late", "none"], titles);
        }
    }

    [DatabaseFact]
    public async Task Pagination_out_of_range_returns_empty_items_with_the_correct_total()
    {
        var (database, factory, client) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            for (var index = 0; index < 5; index++)
            {
                await CreateTaskAsync(client, $$"""{ "title": "task-{{index}}" }""");
            }

            var page = await SendJsonAsync(client, HttpMethod.Get, "/api/tasks?page=2&pageSize=2");
            Assert.Equal(2, page.GetProperty("items").GetArrayLength());
            Assert.Equal(5, page.GetProperty("totalCount").GetInt32());
            Assert.Equal(2, page.GetProperty("page").GetInt32());
            Assert.Equal(2, page.GetProperty("pageSize").GetInt32());

            var outOfRange = await SendJsonAsync(client, HttpMethod.Get, "/api/tasks?page=99&pageSize=20");
            Assert.Empty(outOfRange.GetProperty("items").EnumerateArray());
            Assert.Equal(5, outOfRange.GetProperty("totalCount").GetInt32());
        }
    }

    [DatabaseFact]
    public async Task Category_crud_and_deleting_a_category_uncategorizes_its_tasks()
    {
        var (database, factory, client) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            var work = await CreateCategoryAsync(client, "Work");
            var workId = work.GetProperty("id").GetGuid();
            await CreateCategoryAsync(client, "Alpha");

            // Sorted by name.
            var list = await SendJsonAsync(client, HttpMethod.Get, "/api/categories");
            Assert.Equal(["Alpha", "Work"], list.EnumerateArray().Select(category => category.GetProperty("name").GetString()!).ToArray());

            // Duplicate name (case-insensitive) is a field error.
            using (var duplicate = await client.PostAsync(
                "/api/categories",
                new StringContent("""{ "name": "work" }""", Encoding.UTF8, "application/json")))
            {
                Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
                var errors = JsonDocument.Parse(await duplicate.Content.ReadAsStringAsync()).RootElement.GetProperty("errors");
                Assert.True(errors.TryGetProperty("name", out _));
            }

            // Update.
            var renamed = await SendJsonAsync(client, HttpMethod.Put, $"/api/categories/{workId}", """{ "name": "Office", "color": "#AABBCC" }""");
            Assert.Equal("Office", renamed.GetProperty("name").GetString());
            Assert.Equal("#AABBCC", renamed.GetProperty("color").GetString());

            // A task in the category, then delete it: the task becomes uncategorized.
            var task = await CreateTaskAsync(client, $$"""{ "title": "In category", "categoryId": "{{workId}}" }""");
            Assert.Equal("Office", task.GetProperty("categoryName").GetString());

            using (var deleted = await client.DeleteAsync($"/api/categories/{workId}"))
            {
                Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
            }

            var after = await SendJsonAsync(client, HttpMethod.Get, $"/api/tasks/{task.GetProperty("id").GetGuid()}");
            Assert.Equal(JsonValueKind.Null, after.GetProperty("categoryId").ValueKind);
            Assert.Equal(JsonValueKind.Null, after.GetProperty("categoryName").ValueKind);

            using (var missing = await client.DeleteAsync($"/api/categories/{workId}"))
            {
                Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
            }

            using (var missingPut = await client.PutAsync($"/api/categories/{workId}", JsonContent.Create(new { name = "x" })))
            {
                Assert.Equal(HttpStatusCode.NotFound, missingPut.StatusCode);
            }
        }
    }

    [DatabaseFact]
    public async Task Invalid_query_parameters_return_all_errors_at_once()
    {
        var (database, factory, client) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            using var response = await client.GetAsync("/api/tasks?status=nope&page=0&pageSize=1000&sortBy=nope&sortDir=nope");
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

            var errors = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("errors");
            foreach (var field in new[] { "status", "page", "pageSize", "sortBy", "sortDir" })
            {
                Assert.True(errors.TryGetProperty(field, out _), $"missing error for {field}");
            }
        }
    }

    [DatabaseFact]
    public async Task Swagger_document_contains_the_tasks_endpoints()
    {
        var (database, factory, client) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            var document = JsonDocument.Parse(await client.GetStringAsync("/swagger/v1/swagger.json")).RootElement;
            var paths = document.GetProperty("paths");

            Assert.True(paths.TryGetProperty("/api/tasks", out var tasks));
            Assert.True(tasks.TryGetProperty("get", out _));
            Assert.True(tasks.TryGetProperty("post", out _));
            Assert.True(paths.TryGetProperty("/api/tasks/{id}", out var taskById));
            Assert.True(taskById.TryGetProperty("put", out _));
            Assert.True(taskById.TryGetProperty("delete", out _));
            Assert.True(paths.TryGetProperty("/api/tasks/{id}/status", out _));
            Assert.True(paths.TryGetProperty("/api/categories", out _));
            Assert.True(paths.TryGetProperty("/api/categories/{id}", out _));
        }
    }
}
