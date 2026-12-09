using Microsoft.Extensions.Logging;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Google;

namespace PersonalExecutive.Application.Calendar;

/// <summary>
/// The Calendar reads as the API uses them (D-012): the day and week views with locally computed
/// conflicts, and one event.
/// <para>
/// Every call first checks the stored granted scopes: without the Calendar scope it throws
/// <see cref="CalendarPermissionMissingException"/> (409) <b>before</b> any Google call, so a
/// Gmail-only connection keeps working for Gmail and never reaches Calendar. In fake mode the
/// fake client serves the features and no scope check is needed.
/// </para>
/// </summary>
public interface ICalendarService
{
    Task<CalendarViewResponse> GetDayAsync(DateOnly? date, CancellationToken cancellationToken);

    Task<CalendarViewResponse> GetWeekAsync(DateOnly? start, CancellationToken cancellationToken);

    Task<CalendarEventResponse?> GetEventAsync(string id, CancellationToken cancellationToken);
}

/// <summary>The entries of one calendar read: the events and the conflicting pairs.</summary>
public sealed record CalendarViewEntries(
    IReadOnlyList<CalendarEventSummary> Events,
    IReadOnlyList<CalendarConflictEntry> Conflicts);

/// <summary>
/// The <see cref="ICalendarService"/> implementation. The day/week windows use
/// <c>Calendar:TimeZone</c> (a DST day is 23 or 25 hours), cancelled events are hidden and the
/// conflicts are computed locally from the busy events.
/// </summary>
public sealed class CalendarService(
    ICalendarClient client,
    IGoogleConnectionRepository connections,
    GoogleOptions googleOptions,
    CalendarOptions calendarOptions,
    IClock clock,
    ILogger<CalendarService> logger) : ICalendarService
{
    public async Task<CalendarViewResponse> GetDayAsync(DateOnly? date, CancellationToken cancellationToken)
    {
        var timeZone = calendarOptions.ResolveTimeZone();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.UtcNow, timeZone).DateTime);
        var day = date ?? today;

        return await ReadAsync(CalendarWindows.Day(day, timeZone), timeZone, cancellationToken);
    }

    public async Task<CalendarViewResponse> GetWeekAsync(DateOnly? start, CancellationToken cancellationToken)
    {
        var timeZone = calendarOptions.ResolveTimeZone();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.UtcNow, timeZone).DateTime);

        // The API validates a non-Monday start (400); the default is the current week's Monday.
        var monday = start ?? CalendarWindows.MondayOf(today);
        if (monday.DayOfWeek != DayOfWeek.Monday)
        {
            throw new ArgumentException("A week must start on a Monday.", nameof(start));
        }

        return await ReadAsync(CalendarWindows.Week(monday, timeZone), timeZone, cancellationToken);
    }

    public async Task<CalendarEventResponse?> GetEventAsync(string id, CancellationToken cancellationToken)
    {
        await EnsureCalendarAllowedAsync(cancellationToken);

        var found = await client.GetEventAsync(id, cancellationToken);
        return found is null ? null : new CalendarEventResponse(client.Mode, ToDetail(found));
    }

    /// <summary>
    /// Reads one window and builds the response: cancelled events are dropped, every busy event
    /// gets the ids of the busy events it overlaps, and each conflicting pair is listed once.
    /// </summary>
    private async Task<CalendarViewResponse> ReadAsync(
        CalendarWindow window,
        TimeZoneInfo timeZone,
        CancellationToken cancellationToken)
    {
        await EnsureCalendarAllowedAsync(cancellationToken);

        var events = (await client.ListEventsAsync(window.From, window.To, cancellationToken))
            .Where(calendarEvent => !calendarEvent.IsCancelled)
            .ToArray();

        var listed = Summarize(events);
        logger.LogInformation(
            "Calendar {Operation}: {EventCount} event(s), {ConflictCount} conflict(s).",
            "read window",
            listed.Events.Count,
            listed.Conflicts.Count);

        return new CalendarViewResponse(
            client.Mode,
            CalendarTimeZone.IanaId(timeZone),
            window.From,
            window.To,
            listed.Events,
            listed.Conflicts);
    }

    /// <summary>
    /// The view entries of a day or week read: cancelled events dropped, ordered by start, every
    /// busy event carrying the ids of the busy events it overlaps and each conflicting pair listed
    /// once. Shared with the Dashboard briefing, so it lists exactly the day endpoint's items.
    /// </summary>
    public static CalendarViewEntries Summarize(IEnumerable<CalendarEvent> events)
    {
        ArgumentNullException.ThrowIfNull(events);

        var listed = events
            .Where(calendarEvent => !calendarEvent.IsCancelled)
            .OrderBy(calendarEvent => calendarEvent.Start)
            .ThenBy(calendarEvent => calendarEvent.Id, StringComparer.Ordinal)
            .ToArray();

        var conflicts = CalendarConflicts.Compute(listed);
        var conflictIdsByEvent = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var conflict in conflicts)
        {
            Add(conflictIdsByEvent, conflict.FirstEventId, conflict.SecondEventId);
            Add(conflictIdsByEvent, conflict.SecondEventId, conflict.FirstEventId);
        }

        return new CalendarViewEntries(
            listed
                .Select(calendarEvent => ToSummary(
                    calendarEvent,
                    conflictIdsByEvent.TryGetValue(calendarEvent.Id, out var ids) ? ids : []))
                .ToArray(),
            conflicts
                .Select(conflict => new CalendarConflictEntry(conflict.EventIds, conflict.Start, conflict.End))
                .ToArray());
    }

    /// <summary>
    /// The per-feature scope check (D-012): in live mode the stored grant must contain the
    /// Calendar scope. No Google call is made when it does not.
    /// </summary>
    private async Task EnsureCalendarAllowedAsync(CancellationToken cancellationToken)
    {
        if (!googleOptions.IsConfigured)
        {
            return;
        }

        var connection = await connections.GetAsync(cancellationToken);
        if (connection is null || !GoogleScopes.Grants(connection.Scopes, GoogleScopes.Calendar))
        {
            throw new CalendarPermissionMissingException();
        }
    }

    private static void Add(Dictionary<string, List<string>> map, string eventId, string otherId)
    {
        if (!map.TryGetValue(eventId, out var ids))
        {
            ids = [];
            map[eventId] = ids;
        }

        ids.Add(otherId);
    }

    private static CalendarEventSummary ToSummary(CalendarEvent calendarEvent, IReadOnlyList<string> conflictIds) =>
        new(
            calendarEvent.Id,
            calendarEvent.Summary,
            calendarEvent.Location,
            calendarEvent.Start,
            calendarEvent.End,
            calendarEvent.AllDay,
            calendarEvent.IsBusy,
            calendarEvent.Status,
            calendarEvent.MyResponseStatus,
            calendarEvent.HtmlLink,
            conflictIds);

    internal static CalendarEventDetail ToDetail(CalendarEvent calendarEvent) =>
        new(
            calendarEvent.Id,
            calendarEvent.Status,
            calendarEvent.Summary,
            calendarEvent.Description,
            calendarEvent.Location,
            calendarEvent.Start,
            calendarEvent.End,
            calendarEvent.AllDay,
            calendarEvent.IsBusy,
            calendarEvent.Transparency,
            calendarEvent.MyResponseStatus,
            calendarEvent.OrganizerSelf,
            calendarEvent.HtmlLink);
}
