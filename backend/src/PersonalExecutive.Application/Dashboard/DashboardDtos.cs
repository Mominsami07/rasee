using PersonalExecutive.Domain.Tasks;
using TaskStatus = PersonalExecutive.Domain.Tasks.TaskStatus;

namespace PersonalExecutive.Application.Dashboard;

// The read-only response DTOs of the Dashboard facts endpoints (D-014), camelCase on the wire.
// Nothing here is a request body: both endpoints take only the optional ?date= query.

/// <summary>The values of <see cref="DashboardCalendarFacts.State"/>.</summary>
public static class DashboardCalendarStates
{
    /// <summary>The calendar was read: the events, busy intervals and free slots are complete.</summary>
    public const string Ok = "ok";

    /// <summary>Google was never connected (or is disconnected): no calendar data.</summary>
    public const string NotConnected = "notConnected";

    /// <summary>The stored grant lacks the Calendar scope (a Gmail-only consent): reconnect Google.</summary>
    public const string PermissionMissing = "permissionMissing";

    /// <summary>Google Calendar could not be read right now (an outage, a refusal, a reconnect needed).</summary>
    public const string Unavailable = "unavailable";
}

/// <summary>
/// One task of a briefing list: enough to recognise it, never its description.
/// <see cref="DueDate"/> is <c>yyyy-MM-dd</c> or null.
/// </summary>
public sealed record DashboardTaskItem(
    Guid Id,
    string Title,
    TaskPriority Priority,
    DateOnly? DueDate,
    TaskStatus Status);

/// <summary>The task sections of the briefing. A task appears in at most one of them.</summary>
public sealed record DashboardTaskSections(
    IReadOnlyList<DashboardTaskItem> Overdue,
    IReadOnlyList<DashboardTaskItem> DueToday,
    IReadOnlyList<DashboardTaskItem> HighPriority,
    IReadOnlyList<DashboardTaskItem> InProgress);

/// <summary>
/// Counting facts of the task list for the briefing date: how many tasks are overdue, due today,
/// open (Todo or InProgress; Done and Cancelled are not open) and in progress.
/// <see cref="InProgress"/> counts every InProgress task, wherever the sections listed it, so the
/// tile is not 0 just because an in-progress task is also overdue or high priority.
/// </summary>
public sealed record DashboardTaskCounts(int Overdue, int DueToday, int Open, int InProgress);

/// <summary>
/// Tasks, sections and counts together. <see cref="InProgressTasks"/> is every InProgress task
/// (the sections are disjoint, so this list is the complete one), ordered by due date (no due
/// date last), then priority descending, then id, at most
/// <see cref="DashboardTaskFacts.InProgressLimit"/>.
/// </summary>
public sealed record DashboardTasksFacts(
    DashboardTaskSections Sections,
    DashboardTaskCounts Counts,
    IReadOnlyList<DashboardTaskItem> InProgressTasks);

/// <summary>
/// The calendar part of the briefing. <see cref="State"/> is always one of
/// <see cref="DashboardCalendarStates"/>; the other fields are filled only when it is
/// <c>ok</c> (empty lists and 0 otherwise), so the briefing still answers without Google.
/// </summary>
public sealed record DashboardCalendarFacts(
    string State,
    IReadOnlyList<Calendar.CalendarEventSummary> Events,
    IReadOnlyList<Calendar.CalendarBusyInterval> Busy,
    int AllDayEventCount,
    IReadOnlyList<Calendar.CalendarBusyInterval> FreeSlots)
{
    public static DashboardCalendarFacts Empty(string state) => new(state, [], [], 0, []);
}

/// <summary>
/// <c>GET /api/dashboard/briefing?date=</c>: the facts the daily plan is built from.
/// <see cref="Date"/> is the briefing date (the query or today), <see cref="TimeZone"/> the single
/// planning zone (IANA id) and <see cref="GeneratedAt"/> "now" in that zone.
/// </summary>
public sealed record DashboardBriefingResponse(
    DateOnly Date,
    string TimeZone,
    DateTimeOffset GeneratedAt,
    DashboardTasksFacts Tasks,
    DashboardCalendarFacts Calendar);

/// <summary>
/// <c>GET /api/dashboard/summary?date=</c>: what happened on that day, in the zone.
/// <see cref="Completed"/> and <see cref="Created"/> use the date of the instant in the zone (a
/// task completed at 23:30 local belongs to that local day); <see cref="StillOverdue"/> are the
/// tasks overdue as of that date and still open.
/// </summary>
public sealed record DashboardSummaryResponse(
    DateOnly Date,
    string TimeZone,
    DateTimeOffset GeneratedAt,
    IReadOnlyList<DashboardTaskItem> Completed,
    IReadOnlyList<DashboardTaskItem> Created,
    IReadOnlyList<DashboardTaskItem> StillOverdue,
    DashboardSummaryCalendar Calendar);

/// <summary>
/// The calendar part of the summary: <see cref="State"/> as in the briefing,
/// <see cref="EventCount"/> the day's non-cancelled events and <see cref="BusyMinutes"/> the
/// busy time (all-day events are listed but never busy). Zeros when the state is not <c>ok</c>.
/// </summary>
public sealed record DashboardSummaryCalendar(string State, int EventCount, int BusyMinutes)
{
    public static DashboardSummaryCalendar Empty(string state) => new(state, 0, 0);
}
