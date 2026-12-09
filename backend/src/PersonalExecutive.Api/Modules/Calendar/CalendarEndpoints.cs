using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Common;

namespace PersonalExecutive.Api.Modules.Calendar;

/// <summary>
/// The Calendar read endpoints of <c>/api/calendar</c> (D-012): the day view, the week view and one
/// event. Endpoints translate HTTP to application calls; the query is validated in the Application
/// layer (all errors at once) and the failures are mapped by <see cref="CalendarProblemMapping"/>.
/// </summary>
public static class CalendarEndpoints
{
    public static RouteGroupBuilder MapCalendarReadEndpoints(this RouteGroupBuilder group)
    {
        ArgumentNullException.ThrowIfNull(group);

        group.MapGet("/day", DayAsync)
            .WithName("GetCalendarDay")
            .WithSummary("The events and conflicts of one day (default today) in Calendar:TimeZone.")
            .Produces<CalendarViewResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapGet("/week", WeekAsync)
            .WithName("GetCalendarWeek")
            .WithSummary("The events and conflicts of one week (Monday to Sunday) in Calendar:TimeZone.")
            .Produces<CalendarViewResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapGet("/events/{id}", GetEventAsync)
            .WithName("GetCalendarEvent")
            .WithSummary("One event with its plain text description (HTML is never returned).")
            .Produces<CalendarEventResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        return group;
    }

    private static Task<IResult> DayAsync(
        string? date,
        ICalendarService calendar,
        CalendarOptions calendarOptions,
        IClock clock,
        CancellationToken cancellationToken) =>
        CalendarProblemMapping.WithCalendarErrors(async () =>
        {
            // "Today" is today in the calendar's zone (the service resolves the window).
            DateOnly? day = null;
            if (!string.IsNullOrWhiteSpace(date))
            {
                day = CalendarQueryValidator.ParseDay(
                    date,
                    DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.UtcNow, calendarOptions.ResolveTimeZone()).DateTime));
            }

            return TypedResults.Ok(await calendar.GetDayAsync(day, cancellationToken));
        });

    private static Task<IResult> WeekAsync(
        string? start,
        ICalendarService calendar,
        CalendarOptions calendarOptions,
        IClock clock,
        CancellationToken cancellationToken) =>
        CalendarProblemMapping.WithCalendarErrors(async () =>
        {
            // A non-Monday start is a field error before anything is read; empty = this week.
            DateOnly? monday = null;
            if (!string.IsNullOrWhiteSpace(start))
            {
                monday = CalendarQueryValidator.ParseWeekStart(
                    start,
                    DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.UtcNow, calendarOptions.ResolveTimeZone()).DateTime));
            }

            return TypedResults.Ok(await calendar.GetWeekAsync(monday, cancellationToken));
        });

    private static Task<IResult> GetEventAsync(
        string id,
        ICalendarService calendar,
        CancellationToken cancellationToken) =>
        CalendarProblemMapping.WithCalendarErrors(async () =>
        {
            if (!IsValidEventId(id))
            {
                return BadEventId();
            }

            var found = await calendar.GetEventAsync(id, cancellationToken);
            return found is null
                ? TypedResults.Problem(
                    title: "Event not found.",
                    detail: $"No calendar event with id '{id}' exists.",
                    statusCode: StatusCodes.Status404NotFound)
                : TypedResults.Ok(found);
        });

    /// <summary>
    /// Event ids are Google's opaque strings, kept to URL-safe characters and a bounded length
    /// before they reach a URL: 1 to 1024 characters of <c>[A-Za-z0-9_-]</c> (the fake ids use
    /// dashes, Google's base32hex ids only letters and digits).
    /// </summary>
    public static bool IsValidEventId(string? id) =>
        id is { Length: > 0 and <= 1024 } && id.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-');

    private static IResult BadEventId() =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            [CalendarFieldNames.Id] = ["Event ids are 1 to 1024 characters of letters, digits, dashes and underscores."],
        });
}
