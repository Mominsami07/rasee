namespace PersonalExecutive.Api.Modules.Google;

/// <summary>Registration of the Google module (the <c>/api/google</c> route group).</summary>
public static class GoogleModule
{
    public static IEndpointRouteBuilder MapGoogleModule(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGoogleEndpoints();
        return endpoints;
    }
}
