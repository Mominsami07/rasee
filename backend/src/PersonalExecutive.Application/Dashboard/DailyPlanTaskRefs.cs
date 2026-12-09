using System.Text.RegularExpressions;
using PersonalExecutive.Domain.Tasks;
using TaskStatus = PersonalExecutive.Domain.Tasks.TaskStatus;

namespace PersonalExecutive.Application.Dashboard;

/// <summary>
/// Chooses the open tasks of one plan and gives them their short references (D-014), pure and unit
/// tested. Only open tasks (Todo or InProgress) take part, at most
/// <see cref="DailyPlanLimits.MaxTaskRefs"/> (40) with references <c>T1</c>..<c>T40</c>.
/// <para>
/// The order is the one the prompt documents: <b>overdue</b> first, then <b>due today</b>, then the
/// rest by <b>priority</b> (Urgent first), then by <b>due date</b> (no due date last), and the id
/// last so the references are stable for the same task list.
/// </para>
/// <para>
/// The reference map stays on the server: the prompt carries only the reference, and the parser
/// resolves a reference back to the task.
/// </para>
/// </summary>
public static class DailyPlanTaskRefs
{
    /// <summary>The referenced open tasks of a date, in the documented order.</summary>
    public static IReadOnlyList<DailyPlanTaskRef> Select(IEnumerable<TaskItem> tasks, DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(tasks);

        return tasks
            .Where(task => task.Status is TaskStatus.Todo or TaskStatus.InProgress)
            .OrderBy(task => Rank(task, date))
            .ThenByDescending(task => task.Priority)
            .ThenBy(task => task.DueDate is null)
            .ThenBy(task => task.DueDate)
            .ThenBy(task => task.Id)
            .Take(DailyPlanLimits.MaxTaskRefs)
            .Select((task, index) => new DailyPlanTaskRef(index + 1, task, task.IsOverdue(date)))
            .ToArray();
    }

    /// <summary>0 overdue, 1 due today, 2 everything else.</summary>
    private static int Rank(TaskItem task, DateOnly date) =>
        task.IsOverdue(date) ? 0 : task.DueDate == date ? 1 : 2;

    private static readonly Regex RefPattern = new(@"\bT\d+\b", RegexOptions.CultureInvariant);

    /// <summary>
    /// Deterministic safety net for the plan prose (B-006): every whole-word reference that is in
    /// this request's map (<c>T1</c>, <c>T2</c> ... but never <c>T12</c> when only T1 exists) becomes
    /// the task title in double quotes; an unknown reference (<c>T9</c>) is left as it is. The title
    /// is untrusted data: it stays plain text and the UI interpolates it.
    /// </summary>
    public static string NameTasksInProse(string text, IReadOnlyList<DailyPlanTaskRef> tasks)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(tasks);

        return RefPattern.Replace(text, match =>
        {
            var task = tasks.FirstOrDefault(candidate => string.Equals(candidate.Reference, match.Value, StringComparison.Ordinal));
            return task is null ? match.Value : $"\"{task.Task.Title}\"";
        });
    }

    /// <summary>
    /// <see cref="NameTasksInProse"/> followed by the existing length limit: a text over
    /// <paramref name="maxLength"/> after the replacement is cut to it (never dropped for this).
    /// </summary>
    public static string NameTasksInProseWithin(string text, IReadOnlyList<DailyPlanTaskRef> tasks, int maxLength)
    {
        var named = NameTasksInProse(text, tasks);
        return named.Length > maxLength ? named[..maxLength] : named;
    }
}
