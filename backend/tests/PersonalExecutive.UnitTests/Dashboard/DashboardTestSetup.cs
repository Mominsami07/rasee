using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Dashboard;
using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Domain.Tasks;

namespace PersonalExecutive.UnitTests.Dashboard;

/// <summary>
/// Shared pieces of the Dashboard tests: a fixed clock in the planning zone, an in-memory task
/// repository and a scriptable calendar client (no network, no database).
/// </summary>
internal static class DashboardTestSetup
{
    /// <summary>A Tuesday, 2026-12-08, 10:00 in Europe/Berlin (09:00Z).</summary>
    public static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.FromHours(1));

    public static readonly DateOnly Today = new(2026, 12, 8);

    public static TimeZoneInfo Berlin() => CalendarTimeZone.Resolve("Europe/Berlin");

    /// <summary>The clock in the planning zone, at the given instant (Berlin by default).</summary>
    public static FixedClock Clock(DateTimeOffset? now = null, TimeZoneInfo? timeZone = null)
    {
        var zone = timeZone ?? Berlin();
        var instant = now ?? Now;
        return new FixedClock(instant, DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, zone).DateTime), zone);
    }

    public static DashboardOptions Options(string start = "09:00", string end = "17:00") =>
        new() { WorkdayStart = start, WorkdayEnd = end };

    public static TaskItem Task(
        string title,
        TaskStatus status = TaskStatus.Todo,
        TaskPriority priority = TaskPriority.Medium,
        DateOnly? dueDate = null,
        DateTimeOffset? createdAt = null,
        DateTimeOffset? completedAt = null) =>
        new()
        {
            Id = Guid.NewGuid(),
            Title = title,
            Status = status,
            Priority = priority,
            DueDate = dueDate,
            CreatedAtUtc = createdAt ?? Now.AddDays(-1),
            UpdatedAtUtc = Now,
            CompletedAtUtc = completedAt,
        };

    /// <summary>An event in the planning zone on the given day and hours.</summary>
    public static CalendarEvent Event(
        string id,
        DateOnly day,
        int startHour,
        int endHour,
        bool allDay = false,
        string status = CalendarEvent.StatusConfirmed,
        string transparency = CalendarEvent.TransparencyOpaque,
        string? myResponseStatus = null,
        int startMinute = 0,
        int endMinute = 0)
    {
        var start = DashboardFreeSlots.At(day, new TimeOnly(startHour, startMinute), Berlin());
        var end = DashboardFreeSlots.At(day, new TimeOnly(endHour, endMinute), Berlin());
        return new CalendarEvent(id, status, "Untrusted summary", null, null, start, end, allDay, transparency, myResponseStatus, false, null);
    }
}

/// <summary>A clock pinned to one instant, whose zone is the planning zone.</summary>
internal sealed class FixedClock(DateTimeOffset utcNow, DateOnly today, TimeZoneInfo timeZone) : IClock
{
    public DateTimeOffset UtcNow { get; } = utcNow;

    public DateOnly Today { get; } = today;

    public TimeZoneInfo TimeZone { get; } = timeZone;
}

/// <summary>In-memory <see cref="ITaskRepository"/> (the list read is all the Dashboard uses).</summary>
internal sealed class DashboardTaskRepository : ITaskRepository
{
    public List<TaskItem> Items { get; } = [];

    public int ListAllCalls { get; private set; }

    public Task<IReadOnlyList<TaskItem>> ListAllAsync(CancellationToken cancellationToken)
    {
        ListAllCalls++;
        return Task.FromResult<IReadOnlyList<TaskItem>>(Items.ToArray());
    }

    public Task<(IReadOnlyList<TaskItem> Items, int TotalCount)> QueryAsync(TaskQuery query, DateOnly today, CancellationToken cancellationToken) =>
        Task.FromResult(((IReadOnlyList<TaskItem>)Items, Items.Count));

    public Task<TaskItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Items.FirstOrDefault(item => item.Id == id));

    public Task AddAsync(TaskItem task, CancellationToken cancellationToken)
    {
        Items.Add(task);
        return Task.CompletedTask;
    }

    public void Remove(TaskItem task) => Items.Remove(task);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>
/// Scriptable <see cref="ICalendarClient"/>: fixed events, optional exception, call counter.
/// </summary>
internal sealed class DashboardCalendarClient : ICalendarClient
{
    public string Mode { get; set; } = CalendarModes.Live;

    public IReadOnlyList<CalendarEvent> Events { get; set; } = [];

    /// <summary>Thrown by the next list instead of answering (one of the mapped failures).</summary>
    public Exception? Failure { get; set; }

    public int ListCalls { get; private set; }

    public Task<IReadOnlyList<CalendarEvent>> ListEventsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        ListCalls++;
        return Failure is not null
            ? Task.FromException<IReadOnlyList<CalendarEvent>>(Failure)
            : Task.FromResult(Events);
    }

    public Task<CalendarEvent> InsertEventAsync(CalendarEventInsert insert, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("A read never inserts.");

    public Task<CalendarEvent?> GetEventAsync(string id, CancellationToken cancellationToken) =>
        Task.FromResult<CalendarEvent?>(null);
}
