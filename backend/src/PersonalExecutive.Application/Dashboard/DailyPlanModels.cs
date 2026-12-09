using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Domain.Memory;
using PersonalExecutive.Domain.Tasks;
using TaskStatus = PersonalExecutive.Domain.Tasks.TaskStatus;

namespace PersonalExecutive.Application.Dashboard;

/// <summary>
/// One open task as the planning AI sees it (D-014): a short reference <c>T1</c>..<c>Tn</c>, the
/// title (untrusted text), the priority, the due date, the status and whether it is overdue.
/// <see cref="Task"/> is the real task and never leaves the server: the prompt only carries the
/// reference and the fields above, so a Guid is never sent to the model.
/// </summary>
public sealed record DailyPlanTaskRef(int Number, TaskItem Task, bool Overdue)
{
    /// <summary>The short reference the model uses (<c>T1</c>).</summary>
    public string Reference => $"T{Number}";
}

/// <summary>
/// The facts one plan is built from (D-014): the date and zone, the calendar as times only (free
/// slots, busy intervals, all-day count, state) and the open tasks with their short references.
/// It is the output of the briefing plus the task references, and the input of both the prompt and
/// the strict parser (which needs the free slots and the known references).
/// </summary>
public sealed record DailyPlanInput(
    DateOnly Date,
    string TimeZoneId,
    TimeZoneInfo TimeZone,
    IReadOnlyList<CalendarBusyInterval> FreeSlots,
    IReadOnlyList<CalendarBusyInterval> Busy,
    int AllDayEventCount,
    string CalendarState,
    IReadOnlyList<DailyPlanTaskRef> Tasks,
    IReadOnlyList<MemoryItem>? MemoryItems = null)
{
    /// <summary>The task of a reference like <c>T3</c>, or null when the reference is unknown.</summary>
    public DailyPlanTaskRef? FindTask(string? reference)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            return null;
        }

        var trimmed = reference.Trim();
        if (trimmed.Length < 2 || (trimmed[0] != 'T' && trimmed[0] != 't'))
        {
            return null;
        }

        return int.TryParse(trimmed[1..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number)
            ? Tasks.FirstOrDefault(task => task.Number == number)
            : null;
    }
}

/// <summary>A kept time block: the task reference (already resolved), the wall-clock times and the reason.</summary>
public sealed record ParsedPlanBlock(int TaskRefNumber, TimeOnly Start, TimeOnly End, string Reason);

/// <summary>A kept suggestion: a known kind, a known task reference, a validated value and a reason.</summary>
public sealed record ParsedPlanSuggestion(string Kind, int TaskRefNumber, string Value, string Reason);

/// <summary>
/// The strict parse of one model answer: the summary, the kept items and how many items were
/// dropped (an unknown reference, a bad value, a block outside the free slots, ...).
/// </summary>
public sealed record ParsedDailyPlan(
    string Summary,
    IReadOnlyList<ParsedPlanBlock> Blocks,
    IReadOnlyList<ParsedPlanSuggestion> Suggestions,
    IReadOnlyList<string> Assumptions,
    int DroppedCount);
