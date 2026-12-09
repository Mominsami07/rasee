using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalExecutive.Domain.Memory;
using PersonalExecutive.Infrastructure.Persistence;
using PersonalExecutive.IntegrationTests.Infrastructure;

namespace PersonalExecutive.IntegrationTests;

/// <summary>
/// End-to-end tests of the Memory module (D-015) through the HTTP API against a throwaway
/// PostgreSQL database: the CRUD round trip, all field errors at once (body and query), 404s, the
/// duplicate 409 and the 100-item limit 409. They skip without <c>TEST_DATABASE_CONNECTION</c>.
/// </summary>
public sealed class MemoryApiTests
{
    private static async Task<(TestDatabase Database, ApiFactory Factory, HttpClient Client)> CreateAsync()
    {
        var database = await TestDatabase.CreateAsync();
        var factory = new ApiFactory(database.ConnectionString, migrateOnStartup: true);
        var client = factory.CreateClient();
        return (database, factory, client);
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(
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
        var content = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, content.Length == 0 ? default : JsonDocument.Parse(content).RootElement.Clone());
    }

    private static async Task<JsonElement> CreateAsync(HttpClient client, string text, string category = "preference", bool? pinned = null)
    {
        var json = JsonSerializer.Serialize(new { text, category, pinned });
        var (status, body) = await SendAsync(client, HttpMethod.Post, "/api/memory", json);
        Assert.Equal(HttpStatusCode.Created, status);
        return body;
    }

    [DatabaseFact]
    public async Task Memory_crud_round_trip()
    {
        var (database, factory, client) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            // Create: 201 with a Location and the server-set source.
            using (var created = await client.PostAsync(
                "/api/memory",
                new StringContent("""{ "text": "  I prefer deep work before noon  ", "category": "preference" }""", Encoding.UTF8, "application/json")))
            {
                Assert.Equal(HttpStatusCode.Created, created.StatusCode);
                var body = JsonDocument.Parse(await created.Content.ReadAsStringAsync()).RootElement;
                Assert.Equal($"/api/memory/{body.GetProperty("id").GetGuid()}", created.Headers.Location?.ToString());
                Assert.Equal("I prefer deep work before noon", body.GetProperty("text").GetString());
                Assert.Equal("preference", body.GetProperty("category").GetString());
                Assert.Equal("user", body.GetProperty("source").GetString());
                Assert.False(body.GetProperty("pinned").GetBoolean());
            }

            var second = await CreateAsync(client, "No meetings on Friday afternoons", "routine");
            var secondId = second.GetProperty("id").GetGuid();

            // List: newest first (the second was created last).
            var list = await SendAsync(client, HttpMethod.Get, "/api/memory");
            Assert.Equal(HttpStatusCode.OK, list.Status);
            Assert.Equal(2, list.Body.GetArrayLength());
            Assert.Equal("No meetings on Friday afternoons", list.Body[0].GetProperty("text").GetString());

            // The category filter.
            var filtered = await SendAsync(client, HttpMethod.Get, "/api/memory?category=routine");
            Assert.Single(filtered.Body.EnumerateArray());

            // Update: text, category and pin.
            var updated = await SendAsync(
                client,
                HttpMethod.Put,
                $"/api/memory/{secondId}",
                """{ "text": "No meetings on Friday afternoons", "category": "routine", "pinned": true }""");
            Assert.Equal(HttpStatusCode.OK, updated.Status);
            Assert.True(updated.Body.GetProperty("pinned").GetBoolean());

            // The pinned item now lists first.
            var afterPin = await SendAsync(client, HttpMethod.Get, "/api/memory");
            Assert.Equal(secondId, afterPin.Body[0].GetProperty("id").GetGuid());

            // Delete is a real delete, then 404.
            using (var deleted = await client.DeleteAsync($"/api/memory/{secondId}"))
            {
                Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
            }

            var remaining = await SendAsync(client, HttpMethod.Get, "/api/memory");
            Assert.Single(remaining.Body.EnumerateArray());
        }
    }

    [DatabaseFact]
    public async Task A_body_with_several_bad_fields_is_one_400_with_all_errors()
    {
        var (database, factory, client) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            // Wrong JSON type for text, an unknown category, and a text that is a secret.
            var (status, body) = await SendAsync(
                client,
                HttpMethod.Post,
                "/api/memory",
                """{ "text": 5, "category": "nope" }""");
            Assert.Equal(HttpStatusCode.BadRequest, status);
            var errors = body.GetProperty("errors");
            Assert.True(errors.TryGetProperty("text", out _), "missing text error");
            Assert.True(errors.TryGetProperty("category", out _), "missing category error");

            // A newline and a bad category together, plus the secret code.
            var (lineStatus, lineBody) = await SendAsync(
                client,
                HttpMethod.Post,
                "/api/memory",
                """{ "text": "two\nlines", "category": "nope" }""");
            Assert.Equal(HttpStatusCode.BadRequest, lineStatus);
            Assert.Equal(["category", "text"], lineBody.GetProperty("errors").EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ToArray());

            var (secretStatus, secretBody) = await SendAsync(
                client,
                HttpMethod.Post,
                "/api/memory",
                """{ "text": "my key is sk-abcdefghijklmnopqrstuvwx", "category": "other" }""");
            Assert.Equal(HttpStatusCode.BadRequest, secretStatus);
            Assert.StartsWith("memory_secret", secretBody.GetProperty("errors").GetProperty("text")[0].GetString()!, StringComparison.Ordinal);
        }
    }

    [DatabaseFact]
    public async Task A_bad_category_query_is_a_400_with_the_query_error()
    {
        var (database, factory, client) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            var (status, body) = await SendAsync(client, HttpMethod.Get, "/api/memory?category=nope");

            Assert.Equal(HttpStatusCode.BadRequest, status);
            var errors = body.GetProperty("errors");
            Assert.Contains("preference, person, routine, other", errors.GetProperty("category")[0].GetString()!, StringComparison.Ordinal);
        }
    }

    [DatabaseFact]
    public async Task Unknown_ids_are_404_problem_details()
    {
        var (database, factory, client) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            var missing = Guid.NewGuid();

            using (var put = await client.PutAsync($"/api/memory/{missing}", new StringContent("""{ "text": "A note", "category": "other" }""", Encoding.UTF8, "application/json")))
            {
                Assert.Equal(HttpStatusCode.NotFound, put.StatusCode);
                Assert.Equal("application/problem+json", put.Content.Headers.ContentType?.MediaType);
            }

            using (var delete = await client.DeleteAsync($"/api/memory/{missing}"))
            {
                Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
                Assert.Equal("application/problem+json", delete.Content.Headers.ContentType?.MediaType);
            }
        }
    }

    [DatabaseFact]
    public async Task A_duplicate_text_is_a_409_with_the_duplicate_code_on_create_and_update()
    {
        var (database, factory, client) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            await CreateAsync(client, "I prefer mornings", "preference");
            var other = await CreateAsync(client, "I work late", "routine");

            // Create, case-insensitive and trimmed.
            var (createStatus, createBody) = await SendAsync(client, HttpMethod.Post, "/api/memory", """{ "text": "  i PREFER mornings ", "category": "person" }""");
            Assert.Equal(HttpStatusCode.Conflict, createStatus);
            Assert.Equal("memory_duplicate", createBody.GetProperty("code").GetString());
            Assert.EndsWith("/memory_duplicate", createBody.GetProperty("type").GetString()!, StringComparison.Ordinal);

            // Update to another item's text.
            var (updateStatus, updateBody) = await SendAsync(
                client,
                HttpMethod.Put,
                $"/api/memory/{other.GetProperty("id").GetGuid()}",
                """{ "text": "I PREFER MORNINGS", "category": "routine" }""");
            Assert.Equal(HttpStatusCode.Conflict, updateStatus);
            Assert.Equal("memory_duplicate", updateBody.GetProperty("code").GetString());

            // The unique index is real: a direct insert of the same normalized text fails.
            using var scope = factory.Services.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            dbContext.MemoryItems.Add(new MemoryItem
            {
                Id = Guid.NewGuid(),
                Text = "  i prefer mornings  ",
                Category = MemoryCategory.Other,
                Source = MemorySource.User,
                CreatedAtUtc = DateTimeOffset.UtcNow,
                UpdatedAtUtc = DateTimeOffset.UtcNow,
            });
            await Assert.ThrowsAsync<DbUpdateException>(() => dbContext.SaveChangesAsync());
        }
    }

    [DatabaseFact]
    public async Task The_101st_item_is_a_409_with_the_limit_code()
    {
        var (database, factory, client) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            // Seed the 100 items directly (the API rule is what is under test, not the seeding).
            using (var scope = factory.Services.CreateScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var now = DateTimeOffset.UtcNow;
                for (var index = 0; index < MemoryItem.MaxItems; index++)
                {
                    dbContext.MemoryItems.Add(new MemoryItem
                    {
                        Id = Guid.NewGuid(),
                        Text = $"seeded note {index}",
                        Category = MemoryCategory.Other,
                        Source = MemorySource.User,
                        CreatedAtUtc = now.AddMinutes(-index),
                        UpdatedAtUtc = now.AddMinutes(-index),
                    });
                }

                await dbContext.SaveChangesAsync();
            }

            var (status, body) = await SendAsync(client, HttpMethod.Post, "/api/memory", """{ "text": "one too many", "category": "other" }""");

            Assert.Equal(HttpStatusCode.Conflict, status);
            Assert.Equal("memory_limit", body.GetProperty("code").GetString());
            Assert.EndsWith("/memory_limit", body.GetProperty("type").GetString()!, StringComparison.Ordinal);

            // Nothing was written over the limit.
            var list = await SendAsync(client, HttpMethod.Get, "/api/memory");
            Assert.Equal(MemoryItem.MaxItems, list.Body.GetArrayLength());
        }
    }

    [DatabaseFact]
    public async Task Swagger_contains_the_memory_endpoints()
    {
        var (database, factory, client) = await CreateAsync();
        await using (database)
        await using (factory)
        using (client)
        {
            var paths = JsonDocument.Parse(await client.GetStringAsync("/swagger/v1/swagger.json")).RootElement.GetProperty("paths");

            Assert.True(paths.TryGetProperty("/api/memory", out var collection));
            Assert.True(collection.TryGetProperty("get", out _));
            Assert.True(collection.TryGetProperty("post", out _));
            Assert.True(paths.TryGetProperty("/api/memory/{id}", out var byId));
            Assert.True(byId.TryGetProperty("put", out _));
            Assert.True(byId.TryGetProperty("delete", out _));
        }
    }
}
