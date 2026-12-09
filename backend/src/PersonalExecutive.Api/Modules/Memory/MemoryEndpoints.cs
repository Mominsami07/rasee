using PersonalExecutive.Api.Modules;
using PersonalExecutive.Application.Memory;

namespace PersonalExecutive.Api.Modules.Memory;

/// <summary>
/// Minimal API route group for memory (<c>/api/memory</c>, D-015). Endpoints only translate HTTP
/// to application calls: validation and rules live in the Application layer, field errors surface
/// through the global exception handler as a 400 with every error, and the two rule failures
/// (cap, duplicate) are mapped here to 409 problem details.
/// </summary>
public static class MemoryEndpoints
{
    public static RouteGroupBuilder MapMemoryEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var group = endpoints.MapGroup("/api/memory").WithTags("Memory");

        group.MapGet("/", ListAsync)
            .WithName("ListMemoryItems")
            .WithSummary("Lists the saved notes, pinned first then newest, optionally filtered by category.")
            .Produces<IReadOnlyList<MemoryItemResponse>>()
            .ProducesValidationProblem();

        group.MapPost("/", CreateAsync)
            .WithName("CreateMemoryItem")
            .WithSummary("Saves a note (the source is 'user'). Text is 3-300 characters, one line, no secrets; at most 100 items.")
            .Produces<MemoryItemResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPut("/{id:guid}", UpdateAsync)
            .WithName("UpdateMemoryItem")
            .WithSummary("Changes the text, the category or the pin of a saved note.")
            .Produces<MemoryItemResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapDelete("/{id:guid}", DeleteAsync)
            .WithName("DeleteMemoryItem")
            .WithSummary("Deletes a saved note for good.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return group;
    }

    private static async Task<IResult> ListAsync(
        string? category,
        IMemoryService memory,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await memory.ListAsync(new MemoryListQuery(category), cancellationToken));

    private static async Task<IResult> CreateAsync(
        HttpRequest request,
        IMemoryService memory,
        CancellationToken cancellationToken)
    {
        // Binding errors are merged with the semantic ones by the service: one 400 reports all.
        var body = await JsonBodyReader.ReadAsync<CreateMemoryItemRequest>(request, cancellationToken);

        return await MemoryProblemMapping.WithMemoryErrors(async () =>
        {
            var created = await memory.CreateAsync(body.Value ?? new CreateMemoryItemRequest(), cancellationToken, body.Errors);
            return TypedResults.Created($"/api/memory/{created.Id}", created);
        });
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        HttpRequest request,
        IMemoryService memory,
        CancellationToken cancellationToken)
    {
        var body = await JsonBodyReader.ReadAsync<UpdateMemoryItemRequest>(request, cancellationToken);

        return await MemoryProblemMapping.WithMemoryErrors(async () =>
        {
            var updated = await memory.UpdateAsync(id, body.Value ?? new UpdateMemoryItemRequest(), cancellationToken, body.Errors);
            return updated is null ? NotFound(id) : TypedResults.Ok(updated);
        });
    }

    private static async Task<IResult> DeleteAsync(Guid id, IMemoryService memory, CancellationToken cancellationToken)
    {
        var deleted = await memory.DeleteAsync(id, cancellationToken);
        return deleted ? TypedResults.NoContent() : NotFound(id);
    }

    private static IResult NotFound(Guid id) =>
        TypedResults.Problem(
            title: "Memory item not found.",
            detail: $"No memory item with id '{id}' exists.",
            statusCode: StatusCodes.Status404NotFound);
}
