using PersonalExecutive.Domain.Tasks;
using TaskStatus = PersonalExecutive.Domain.Tasks.TaskStatus;

namespace PersonalExecutive.Application.Dashboard;

/// <summary>
/// The task facts of a briefing (D-014), pure and unit tested.
/// <para>
/// Every section is filled in a fixed order and a task is listed at most once (the first section
/// that matches claims it): <b>overdue</b> (<see cref="TaskItem.IsOverdue"/> for the briefing
/// date), <b>due today</b> (due on the date), <b>high priority</b> (open, High or Urgent) and
/// <b>in progress</b>. Only open tasks (Todo or InProgress) take part: Done and Cancelled are
/// never listed, so a completed task with a past due date is not "overdue".
/// </para>
/// <para>
/// A due-today task is never also overdue (the overdue rule needs a due date <i>before</i> the
/// date), but an overdue high-priority task is listed under overdue only, and a high-priority
/// in-progress task under high priority only: no duplicates.
/// </para>
/// </summary>
public static class DashboardTaskFacts
{
    /// <summary>The most InProgress tasks the briefing's in-progress list carries.</summary>
    public const int InProgressLimit = 20;

    /// <summary>True for Todo and InProgress (Done and Cancelled are not open).</summary>
    public static bool IsOpen(TaskItem task)
    {
        ArgumentNullException.ThrowIfNull(task);
        return task.Status is TaskStatus.Todo or TaskStatus.InProgress;
    }

    /// <summary>High and Urgent count as high priority.</summary>
    public static bool IsHighPriority(TaskItem task)
    {
        ArgumentNullException.ThrowIfNull(task);
        return task.Priority is TaskPriority.High or TaskPriority.Urgent;
    }

    /// <summary>The four sections of the briefing for one date.</summary>
    public static DashboardTaskSections Classify(IEnumerable<TaskItem> tasks, DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(tasks);

        var overdue = new List<TaskItem>();
        var dueToday = new List<TaskItem>();
        var highPriority = new List<TaskItem>();
        var inProgress = new List<TaskItem>();
        var listed = new HashSet<Guid>();

        // A stable input order makes the sections deterministic whatever the repository returns.
        foreach (var task in tasks
                     .Where(IsOpen)
                     .OrderBy(task => task.DueDate is null)
                     .ThenBy(task => task.DueDate)
                     .ThenByDescending(task => task.Priority)
                     .ThenBy(task => task.Id))
        {
            if (!listed.Add(task.Id))
            {
                continue;
            }

            if (task.IsOverdue(date))
            {
                overdue.Add(task);
            }
            else if (task.DueDate == date)
            {
                dueToday.Add(task);
            }
            else if (IsHighPriority(task))
            {
                highPriority.Add(task);
            }
            else if (task.Status == TaskStatus.InProgress)
            {
                inProgress.Add(task);
            }
            else
            {
                listed.Remove(task.Id);
            }
        }

        return new DashboardTaskSections(ToItems(overdue), ToItems(dueToday), ToItems(highPriority), ToItems(inProgress));
    }

    /// <summary>
    /// The counts of the task list for one date (all tasks, open or not, for "open").
    /// <see cref="DashboardTaskCounts.InProgress"/> is every InProgress task: InProgress is open by
    /// definition, and the count does not depend on which section listed it.
    /// </summary>
    public static DashboardTaskCounts Counts(IEnumerable<TaskItem> tasks, DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(tasks);

        var all = tasks.ToArray();
        return new DashboardTaskCounts(
            all.Count(task => task.IsOverdue(date)),
            all.Count(task => IsOpen(task) && task.DueDate == date),
            all.Count(IsOpen),
            all.Count(task => task.Status == TaskStatus.InProgress));
    }

    /// <summary>
    /// Every InProgress task as a briefing item, independent of the disjoint sections: due date
    /// first (no due date last), then priority descending, then id, at most
    /// <see cref="InProgressLimit"/>.
    /// </summary>
    public static IReadOnlyList<DashboardTaskItem> InProgressTasks(IEnumerable<TaskItem> tasks)
    {
        ArgumentNullException.ThrowIfNull(tasks);

        return tasks
            .Where(task => task.Status == TaskStatus.InProgress)
            .OrderBy(task => task.DueDate is null)
            .ThenBy(task => task.DueDate)
            .ThenByDescending(task => task.Priority)
            .ThenBy(task => task.Id)
            .Take(InProgressLimit)
            .Select(ToItem)
            .ToArray();
    }

    /// <summary>The task facts of a briefing: sections, counts and the in-progress list together.</summary>
    public static DashboardTasksFacts Facts(IEnumerable<TaskItem> tasks, DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(tasks);

        var all = tasks.ToArray();
        return new DashboardTasksFacts(Classify(all, date), Counts(all, date), InProgressTasks(all));
    }

    /// <summary>One task as a briefing item.</summary>
    public static DashboardTaskItem ToItem(TaskItem task) =>
        new(task.Id, task.Title, task.Priority, task.DueDate, task.Status);

    private static IReadOnlyList<DashboardTaskItem> ToItems(IEnumerable<TaskItem> tasks) =>
        tasks.Select(ToItem).ToArray();
}
