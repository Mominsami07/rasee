using PersonalExecutive.Application.Google;

namespace PersonalExecutive.Api.Modules.Google;

/// <summary>
/// Minimal API route group for the shared Google connection (<c>/api/google</c>), D-009.
/// <para>
/// The callback is opened by the browser, so it answers with a 302 to the frontend settings page and
/// never with JSON. Only a fixed result word travels in that redirect: never the code, the state or
/// an error text from Google.
/// </para>
/// </summary>
public static class GoogleEndpoints
{
    public static RouteGroupBuilder MapGoogleEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var group = endpoints.MapGroup("/api/google").WithTags("Google");

        group.MapPost("/oauth/start", StartAsync)
            .WithName("StartGoogleOAuth")
            .WithSummary("Creates a single-use PKCE state and returns the Google consent URL.")
            .Produces<GoogleStartResponse>()
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/oauth/callback", CallbackAsync)
            .WithName("GoogleOAuthCallback")
            .WithSummary("Handles Google's redirect: consumes the state and stores the encrypted tokens.")
            .Produces(StatusCodes.Status302Found);

        group.MapGet("/status", StatusAsync)
            .WithName("GetGoogleStatus")
            .WithSummary("Reports fake/live mode, connection status, scopes and why a reconnect is needed.")
            .Produces<GoogleStatusResponse>();

        group.MapPost("/disconnect", DisconnectAsync)
            .WithName("DisconnectGoogle")
            .WithSummary("Revokes the stored token (best effort) and deletes the connection.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return group;
    }

    private static async Task<IResult> StartAsync(IGoogleConnectionService service, CancellationToken cancellationToken)
    {
        try
        {
            return TypedResults.Ok(await service.StartAsync(cancellationToken));
        }
        catch (GoogleNotConfiguredException exception)
        {
            return NotConfigured(exception.Message);
        }
    }

    private static async Task<IResult> CallbackAsync(
        HttpRequest request,
        IGoogleConnectionService service,
        GoogleOptions options,
        CancellationToken cancellationToken)
    {
        var query = request.Query;

        // Only scalar values: a repeated parameter is a malformed callback, not a hint to pick one.
        var code = Single(query, "code");
        var state = Single(query, "state");
        var error = Single(query, "error");

        var result = await service.HandleCallbackAsync(code, state, error, cancellationToken);
        return TypedResults.Redirect(BuildFrontendRedirect(options.FrontendBaseUrl, result));
    }

    private static async Task<IResult> StatusAsync(IGoogleConnectionService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.GetStatusAsync(cancellationToken));

    private static async Task<IResult> DisconnectAsync(IGoogleConnectionService service, CancellationToken cancellationToken)
    {
        try
        {
            await service.DisconnectAsync(cancellationToken);
            return TypedResults.NoContent();
        }
        catch (GoogleNotConfiguredException exception)
        {
            return NotConfigured(exception.Message);
        }
    }

    /// <summary>
    /// <c>{frontend}/settings/google?result=connected|denied|invalid_state|error</c>. A fixed word
    /// only: the outcome is mapped, never copied from the request.
    /// </summary>
    public static string BuildFrontendRedirect(string frontendBaseUrl, GoogleCallbackResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        var word = result.Outcome switch
        {
            GoogleCallbackOutcome.Connected => "connected",
            GoogleCallbackOutcome.Denied => "denied",
            GoogleCallbackOutcome.InvalidState => "invalid_state",
            _ => "error",
        };

        return $"{frontendBaseUrl.TrimEnd('/')}/settings/google?result={word}";
    }

    private static string? Single(IQueryCollection query, string name) =>
        query.TryGetValue(name, out var values) && values.Count == 1 ? values[0] : null;

    private static IResult NotConfigured(string detail) =>
        TypedResults.Problem(
            title: "Google is not configured.",
            detail: detail,
            statusCode: StatusCodes.Status409Conflict);
}
