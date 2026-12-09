namespace PersonalExecutive.Api.Modules.Tasks;

/// <summary>Registration of the Tasks module (tasks and categories route groups).</summary>
public static class TasksModule
{
    public static IEndpointRouteBuilder MapTasksModule(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapTaskEndpoints();
        endpoints.MapCategoryEndpoints();
        return endpoints;
    }
}
