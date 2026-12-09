using PersonalExecutive.Api.Modules;
using PersonalExecutive.Application.Tasks;

namespace PersonalExecutive.Api.Modules.Tasks;

/// <summary>Minimal API route group for categories (<c>/api/categories</c>).</summary>
public static class CategoryEndpoints
{
    public static RouteGroupBuilder MapCategoryEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var group = endpoints.MapGroup("/api/categories").WithTags("Categories");

        group.MapGet("/", ListAsync)
            .WithName("ListCategories")
            .WithSummary("Lists categories sorted by name.")
            .Produces<IReadOnlyList<CategoryResponse>>();

        group.MapPost("/", CreateAsync)
            .WithName("CreateCategory")
            .Produces<CategoryResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapPut("/{id:guid}", UpdateAsync)
            .WithName("UpdateCategory")
            .Produces<CategoryResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/{id:guid}", DeleteAsync)
            .WithName("DeleteCategory")
            .WithSummary("Deletes a category; its tasks become uncategorized.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return group;
    }

    private static async Task<IResult> ListAsync(ICategoryService categories, CancellationToken cancellationToken) =>
        TypedResults.Ok(await categories.ListAsync(cancellationToken));

    private static async Task<IResult> CreateAsync(
        HttpRequest request,
        ICategoryService categories,
        CancellationToken cancellationToken)
    {
        // Binding errors are merged with the semantic ones by the service (one 400 with all errors).
        var body = await JsonBodyReader.ReadAsync<CategoryRequest>(request, cancellationToken);

        var created = await categories.CreateAsync(body.Value ?? new CategoryRequest(), cancellationToken, body.Errors);
        return TypedResults.Created($"/api/categories/{created.Id}", created);
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        HttpRequest request,
        ICategoryService categories,
        CancellationToken cancellationToken)
    {
        var body = await JsonBodyReader.ReadAsync<CategoryRequest>(request, cancellationToken);

        var updated = await categories.UpdateAsync(id, body.Value ?? new CategoryRequest(), cancellationToken, body.Errors);
        return updated is null ? NotFound(id) : TypedResults.Ok(updated);
    }

    private static async Task<IResult> DeleteAsync(Guid id, ICategoryService categories, CancellationToken cancellationToken)
    {
        var deleted = await categories.DeleteAsync(id, cancellationToken);
        return deleted ? TypedResults.NoContent() : NotFound(id);
    }

    private static IResult NotFound(Guid id) =>
        TypedResults.Problem(
            title: "Category not found.",
            detail: $"No category with id '{id}' exists.",
            statusCode: StatusCodes.Status404NotFound);
}
