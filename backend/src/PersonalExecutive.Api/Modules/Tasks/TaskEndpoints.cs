using PersonalExecutive.Api.Modules;
using PersonalExecutive.Application.Tasks;

namespace PersonalExecutive.Api.Modules.Tasks;

/// <summary>
/// Minimal API route group for tasks (<c>/api/tasks</c>). Endpoints only translate HTTP to
/// application calls: validation and rules live in the Application/Domain layers, and field
/// errors surface through the global exception handler as 400 problem details.
/// </summary>
public static class TaskEndpoints
{
    public static RouteGroupBuilder MapTaskEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var group = endpoints.MapGroup("/api/tasks").WithTags("Tasks");

        group.MapGet("/", ListAsync)
            .WithName("ListTasks")
            .WithSummary("Lists tasks with filters, sorting and paging.")
            .Produces<TaskPageResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapGet("/{id:guid}", GetByIdAsync)
            .WithName("GetTask")
            .Produces<TaskResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/", CreateAsync)
            .WithName("CreateTask")
            .Produces<TaskResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapPut("/{id:guid}", UpdateAsync)
            .WithName("UpdateTask")
            .Produces<TaskResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPatch("/{id:guid}/status", ChangeStatusAsync)
            .WithName("ChangeTaskStatus")
            .Produces<TaskResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/{id:guid}", DeleteAsync)
            .WithName("DeleteTask")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return group;
    }

    private static async Task<IResult> ListAsync(
        [AsParameters] TaskQueryRequest query,
        ITaskService tasks,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await tasks.ListAsync(query, cancellationToken));

    private static async Task<IResult> GetByIdAsync(Guid id, ITaskService tasks, CancellationToken cancellationToken)
    {
        var task = await tasks.GetByIdAsync(id, cancellationToken);
        return task is null ? NotFound(id) : TypedResults.Ok(task);
    }

    private static async Task<IResult> CreateAsync(
        HttpRequest request,
        ITaskService tasks,
        CancellationToken cancellationToken)
    {
        // Binding errors are handed to the service, which merges them with the semantic errors,
        // so one response reports every problem (a type error does not hide "Title is required.").
        var body = await JsonBodyReader.ReadAsync<CreateTaskRequest>(request, cancellationToken);

        var created = await tasks.CreateAsync(body.Value ?? new CreateTaskRequest(), cancellationToken, body.Errors);
        return TypedResults.Created($"/api/tasks/{created.Id}", created);
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        HttpRequest request,
        ITaskService tasks,
        CancellationToken cancellationToken)
    {
        var body = await JsonBodyReader.ReadAsync<UpdateTaskRequest>(request, cancellationToken);

        var updated = await tasks.UpdateAsync(id, body.Value ?? new UpdateTaskRequest(), cancellationToken, body.Errors);
        return updated is null ? NotFound(id) : TypedResults.Ok(updated);
    }

    private static async Task<IResult> ChangeStatusAsync(
        Guid id,
        HttpRequest request,
        ITaskService tasks,
        CancellationToken cancellationToken)
    {
        var body = await JsonBodyReader.ReadAsync<ChangeTaskStatusRequest>(request, cancellationToken);

        var updated = await tasks.ChangeStatusAsync(id, body.Value ?? new ChangeTaskStatusRequest(), cancellationToken, body.Errors);
        return updated is null ? NotFound(id) : TypedResults.Ok(updated);
    }

    private static async Task<IResult> DeleteAsync(Guid id, ITaskService tasks, CancellationToken cancellationToken)
    {
        var deleted = await tasks.DeleteAsync(id, cancellationToken);
        return deleted ? TypedResults.NoContent() : NotFound(id);
    }

    private static IResult NotFound(Guid id) =>
        TypedResults.Problem(
            title: "Task not found.",
            detail: $"No task with id '{id}' exists.",
            statusCode: StatusCodes.Status404NotFound);
}
