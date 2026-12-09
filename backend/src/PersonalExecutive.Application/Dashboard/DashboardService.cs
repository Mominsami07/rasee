using System.Globalization;
using Microsoft.Extensions.Logging;
using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Google;
using PersonalExecutive.Application.Tasks;

namespace PersonalExecutive.Application.Dashboard;

/// <summary>
/// The Dashboard facts of D-014 (no AI): the daily briefing and the daily summary.
/// </summary>
public interface IDashboardService
{
    /// <summary><c>GET /api/dashboard/briefing?date=</c>: tasks and calendar facts for one day (default today).</summary>
    Task<DashboardBriefingResponse> GetBriefingAsync(DateOnly? date, CancellationToken cancellationToken);

    /// <summary><c>GET /api/dashboard/summary?date=</c>: what happened on one day (default today).</summary>
    Task<DashboardSummaryResponse> GetSummaryAsync(DateOnly? date, CancellationToken cancellationToken);
}

/// <summary>
/// The <see cref="IDashboardService"/> implementation, read-only: it reads tasks from the task
/// repository and the day's events from the calendar, and writes nothing anywhere.
/// <para>
/// <b>One zone</b> (D-014): the planning zone is <c>Calendar:TimeZone</c> (empty = the machine's
/// zone), which the startup check forces to equal <c>App:TimeZone</c>. Every date decision (today,
/// overdue, due today, a task completed on a day) is made in that zone.
/// </para>
/// <para>
/// <b>The briefing never fails because of Google:</b> a missing connection, a missing Calendar
/// scope or a Calendar failure becomes a <c>calendarState</c> (<c>notConnected</c>,
/// <c>permissionMissing</c>, <c>unavailable</c>) with empty calendar fields, and the tasks part is
/// still answered.
/// </para>
/// </summary>
public sealed class DashboardService(
    ITaskRepository tasks,
    ICalendarClient calendarClient,
    IGoogleConnectionRepository connections,
    GoogleOptions googleOptions,
    CalendarOptions calendarOptions,
    DashboardOptions dashboardOptions,
    IClock clock,
    ILogger<DashboardService> logger) : IDashboardService
{
    public async Task<DashboardBriefingResponse> GetBriefingAsync(DateOnly? date, CancellationToken cancellationToken)
    {
        var timeZone = calendarOptions.ResolveTimeZone();
        var now = clock.UtcNow;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, timeZone).DateTime);
        var day = date ?? today;

        var allTasks = await tasks.ListAllAsync(cancellationToken);
        var taskFacts = DashboardTaskFacts.Facts(allTasks, day);

        var read = await ReadCalendarAsync(day, timeZone, cancellationToken);
        DashboardCalendarFacts calendar;
        if (read.State == DashboardCalendarStates.Ok)
        {
            var busy = CalendarBusyIntervals.Merge(read.Events, read.Window.From, read.Window.To);
            calendar = new DashboardCalendarFacts(
                DashboardCalendarStates.Ok,
                CalendarService.Summarize(read.Events).Events,
                busy,
                read.Events.Count(calendarEvent => calendarEvent.AllDay && !calendarEvent.IsCancelled),
                FreeSlots(day, today, now, timeZone, busy));
        }
        else
        {
            calendar = DashboardCalendarFacts.Empty(read.State);
        }

        return new DashboardBriefingResponse(day, CalendarTimeZone.IanaId(timeZone), CalendarInstants.ToZone(now, timeZone), taskFacts, calendar);
    }

    public async Task<DashboardSummaryResponse> GetSummaryAsync(DateOnly? date, CancellationToken cancellationToken)
    {
        var timeZone = calendarOptions.ResolveTimeZone();
        var now = clock.UtcNow;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, timeZone).DateTime);
        var day = date ?? today;

        var allTasks = await tasks.ListAllAsync(cancellationToken);
        var completed = allTasks
            .Where(task => task.CompletedAtUtc is { } completedAt && DayOf(completedAt, timeZone) == day)
            .OrderBy(task => task.CompletedAtUtc)
            .ThenBy(task => task.Id)
            .Select(DashboardTaskFacts.ToItem)
            .ToArray();
        var created = allTasks
            .Where(task => DayOf(task.CreatedAtUtc, timeZone) == day)
            .OrderBy(task => task.CreatedAtUtc)
            .ThenBy(task => task.Id)
            .Select(DashboardTaskFacts.ToItem)
            .ToArray();
        var stillOverdue = allTasks
            .Where(task => DashboardTaskFacts.IsOpen(task) && task.IsOverdue(day))
            .OrderBy(task => task.DueDate)
            .ThenByDescending(task => task.Priority)
            .ThenBy(task => task.Id)
            .Select(DashboardTaskFacts.ToItem)
            .ToArray();

        var read = await ReadCalendarAsync(day, timeZone, cancellationToken);
        var calendar = read.State == DashboardCalendarStates.Ok
            ? new DashboardSummaryCalendar(
                DashboardCalendarStates.Ok,
                read.Events.Count(calendarEvent => !calendarEvent.IsCancelled),
                (int)CalendarBusyIntervals.Merge(read.Events, read.Window.From, read.Window.To)
                    .Sum(interval => (interval.End - interval.Start).TotalMinutes))
            : DashboardSummaryCalendar.Empty(read.State);

        return new DashboardSummaryResponse(day, CalendarTimeZone.IanaId(timeZone), CalendarInstants.ToZone(now, timeZone), completed, created, stillOverdue, calendar);
    }

    /// <summary>The local date of an instant in the planning zone.</summary>
    public static DateOnly DayOf(DateTimeOffset instant, TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(timeZone);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, timeZone).DateTime);
    }

    /// <summary>
    /// Reads the day's events, or reports why the calendar is not available. The state is decided
    /// in the documented order: not connected, permission missing, then any Calendar failure is
    /// <c>unavailable</c> (the reason is logged by its type name, never thrown to the caller, and
    /// never a Google body).
    /// </summary>
    private async Task<DashboardCalendarRead> ReadCalendarAsync(
        DateOnly day,
        TimeZoneInfo timeZone,
        CancellationToken cancellationToken)
    {
        var window = CalendarWindows.Day(day, timeZone);

        if (googleOptions.IsConfigured)
        {
            var connection = await connections.GetAsync(cancellationToken);
            if (connection is null)
            {
                return DashboardCalendarRead.Unavailable(DashboardCalendarStates.NotConnected, window);
            }

            if (!GoogleScopes.Grants(connection.Scopes, GoogleScopes.Calendar))
            {
                return DashboardCalendarRead.Unavailable(DashboardCalendarStates.PermissionMissing, window);
            }
        }

        try
        {
            var events = await calendarClient.ListEventsAsync(window.From, window.To, cancellationToken);
            return new DashboardCalendarRead(DashboardCalendarStates.Ok, events, window);
        }
        catch (Exception exception) when (
            exception is CalendarPermissionMissingException
                or CalendarUnavailableException
                or CalendarTooManyPagesException
                or CalendarRequestException
                or GoogleNotConfiguredException
                or GoogleReconnectRequiredException
                or GoogleTokenException)
        {
            // The briefing still answers without the calendar; the reason stays server-side.
            logger.LogWarning(
                "Dashboard calendar read for {Day}: the calendar is unavailable ({Failure}).",
                day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                exception.GetType().Name);
            return DashboardCalendarRead.Unavailable(DashboardCalendarStates.Unavailable, window);
        }
    }

    /// <summary>
    /// The free slots of the day: none for a past date, from the workday start for a future date,
    /// and for today from "now" rounded up to the next quarter hour.
    /// </summary>
    private IReadOnlyList<CalendarBusyInterval> FreeSlots(
        DateOnly day,
        DateOnly today,
        DateTimeOffset now,
        TimeZoneInfo timeZone,
        IReadOnlyList<CalendarBusyInterval> busy)
    {
        if (day < today)
        {
            return [];
        }

        var (workdayStart, workdayEnd) = dashboardOptions.ResolveWorkday();
        var notBefore = day == today ? DashboardFreeSlots.RoundUpToQuarterHour(now, timeZone) : (DateTimeOffset?)null;

        return DashboardFreeSlots.Compute(day, timeZone, workdayStart, workdayEnd, busy, notBefore);
    }
}

/// <summary>
/// The outcome of reading one calendar day for the Dashboard: the state (<c>ok</c> or why not),
/// the day's events (only meaningful when ok) and the day window.
/// </summary>
public sealed record DashboardCalendarRead(string State, IReadOnlyList<CalendarEvent> Events, CalendarWindow Window)
{
    public static DashboardCalendarRead Unavailable(string state, CalendarWindow window) => new(state, [], window);
}
