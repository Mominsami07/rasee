using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Dashboard;

namespace PersonalExecutive.Api.Modules.Dashboard;

/// <summary>
/// The Dashboard read endpoints (D-014): <c>GET /api/dashboard/briefing</c> and
/// <c>GET /api/dashboard/summary</c>. Both are read-only and take only the optional
/// <c>?date=yyyy-MM-dd</c> (default today in the planning zone); a bad date is a 400 with the
/// field error, and the briefing always answers 200 (a calendar problem becomes its
/// <c>calendarState</c>, never an HTTP error).
/// </summary>
public static class DashboardEndpoints
{
    public static RouteGroupBuilder MapDashboardEndpoints(this RouteGroupBuilder group)
    {
        ArgumentNullException.ThrowIfNull(group);

        group.MapGet("/briefing", BriefingAsync)
            .WithName("GetDashboardBriefing")
            .WithSummary("The daily briefing facts: overdue, due today, high-priority and in-progress tasks, the day's calendar, busy intervals and free slots.")
            .Produces<DashboardBriefingResponse>()
            .ProducesValidationProblem();

        group.MapGet("/summary", SummaryAsync)
            .WithName("GetDashboardSummary")
            .WithSummary("The daily summary facts: tasks completed and created that day (in the planning zone), still overdue, event count and busy minutes.")
            .Produces<DashboardSummaryResponse>()
            .ProducesValidationProblem();

        return group;
    }

    private static async Task<IResult> BriefingAsync(
        string? date,
        IDashboardService dashboard,
        CalendarOptions calendarOptions,
        IClock clock,
        CancellationToken cancellationToken)
    {
        var day = ParseDate(date, calendarOptions, clock);
        return TypedResults.Ok(await dashboard.GetBriefingAsync(day, cancellationToken));
    }

    private static async Task<IResult> SummaryAsync(
        string? date,
        IDashboardService dashboard,
        CalendarOptions calendarOptions,
        IClock clock,
        CancellationToken cancellationToken)
    {
        var day = ParseDate(date, calendarOptions, clock);
        return TypedResults.Ok(await dashboard.GetSummaryAsync(day, cancellationToken));
    }

    /// <summary>
    /// The optional date, validated in the planning zone (a ValidationException becomes the 400
    /// problem details in the global handler).
    /// </summary>
    private static DateOnly ParseDate(string? date, CalendarOptions calendarOptions, IClock clock)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.UtcNow, calendarOptions.ResolveTimeZone()).DateTime);
        return DashboardQueryValidator.ParseDate(date, today);
    }
}
