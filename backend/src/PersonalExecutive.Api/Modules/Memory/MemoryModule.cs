using PersonalExecutive.Application.Memory;

namespace PersonalExecutive.Api.Modules.Memory;

/// <summary>
/// Registers the Memory module (D-015): the service over its repository, and the
/// <c>/api/memory</c> route group (<see cref="MapMemoryEndpoints"/>).
/// </summary>
public static class MemoryModule
{
    public static IServiceCollection AddMemoryModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IMemoryService, MemoryService>();
        return services;
    }

    public static IEndpointRouteBuilder MapMemoryModule(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapMemoryEndpoints();
        return endpoints;
    }
}
