using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Google;

namespace PersonalExecutive.Api.Modules.Calendar;

/// <summary>
/// One mapping for every Calendar failure of the endpoints:
/// <list type="bullet">
/// <item>a missing Calendar scope: 409 with the code <c>calendar_permission_missing</c>;</item>
/// <item>not connected or a reconnect: 409 (never a 500);</item>
/// <item>a temporary Google failure (429, 5xx, timeout, token endpoint): 503;</item>
/// <item>a refusal (403 and others): 502 with Google's reason code only.</item>
/// </list>
/// The detail is always a safe sentence, never a raw Google body.
/// </summary>
public static class CalendarProblemMapping
{
    public static IResult PermissionMissing() =>
        TypedResults.Problem(
            title: "Calendar permission is missing.",
            detail: CalendarPermissionMissingException.DefaultMessage,
            statusCode: StatusCodes.Status409Conflict,
            type: CalendarProblemCodes.TypeOf(CalendarProblemCodes.PermissionMissing),
            extensions: new Dictionary<string, object?> { ["code"] = CalendarProblemCodes.PermissionMissing });

    /// <summary>The problem details of a Calendar/Google failure, or null when it is not one.</summary>
    public static IResult? ToProblem(Exception exception) => exception switch
    {
        CalendarPermissionMissingException => PermissionMissing(),
        GoogleNotConfiguredException notConfigured => Conflict("Google is not connected.", notConfigured.Message),
        GoogleReconnectRequiredException reconnect => Conflict("Google reconnect needed.", reconnect.Message),
        GoogleTokenException token => Unavailable(token.Message),
        CalendarUnavailableException unavailable => Unavailable(unavailable.Message),
        CalendarTooManyPagesException tooManyPages => TypedResults.Problem(
            title: "Calendar is unavailable.",
            detail: tooManyPages.Message,
            statusCode: StatusCodes.Status503ServiceUnavailable,
            type: CalendarProblemCodes.TypeOf(CalendarProblemCodes.TooManyPages),
            extensions: new Dictionary<string, object?> { ["code"] = CalendarProblemCodes.TooManyPages }),
        CalendarRequestException refused => Refused(refused),
        _ => null,
    };

    /// <summary>Runs an endpoint action and maps the known failures (the others keep propagating).</summary>
    public static async Task<IResult> WithCalendarErrors(Func<Task<IResult>> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        try
        {
            return await action();
        }
        catch (Exception exception) when (ToProblem(exception) is { } mapped)
        {
            return mapped;
        }
    }

    private static IResult Conflict(string title, string detail) =>
        TypedResults.Problem(title: title, detail: detail, statusCode: StatusCodes.Status409Conflict);

    private static IResult Unavailable(string detail) =>
        TypedResults.Problem(
            title: "Calendar is unavailable.",
            detail: detail,
            statusCode: StatusCodes.Status503ServiceUnavailable);

    private static IResult Refused(CalendarRequestException refused) =>
        TypedResults.Problem(
            title: "Google Calendar refused the request.",
            detail: $"Google answered {refused.StatusCode} ({refused.ErrorCode}). Check that the Calendar API is enabled for the Cloud project and try again.",
            statusCode: StatusCodes.Status502BadGateway,
            extensions: new Dictionary<string, object?> { ["code"] = refused.ErrorCode });
}
