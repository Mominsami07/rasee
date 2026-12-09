using PersonalExecutive.Application.Dashboard;
using PersonalExecutive.Domain.Tasks;
using static PersonalExecutive.UnitTests.Dashboard.DashboardTestSetup;

namespace PersonalExecutive.UnitTests.Dashboard;

/// <summary>
/// <see cref="DashboardTaskFacts"/>: every open task lands in at most one section (overdue, due
/// today, high priority, in progress), Done and Cancelled never appear, and Urgent counts as high
/// priority.
/// </summary>
public sealed class DashboardTaskFactsTests
{
    private static readonly DateOnly Day = new(2026, 12, 8);

    [Fact]
    public void Overdue_due_today_high_priority_and_in_progress_are_classified_without_duplicates()
    {
        var overdueHigh = Task("Overdue urgent", priority: TaskPriority.Urgent, dueDate: Day.AddDays(-2));
        var overdueInProgress = Task("Overdue in progress", TaskStatus.InProgress, dueDate: Day.AddDays(-1));
        var dueTodayHigh = Task("Due today high", priority: TaskPriority.High, dueDate: Day);
        var highInProgress = Task("High in progress", TaskStatus.InProgress, priority: TaskPriority.High);
        var plainInProgress = Task("In progress", TaskStatus.InProgress);
        var plain = Task("Plain");

        var sections = DashboardTaskFacts.Classify(
            [plain, plainInProgress, dueTodayHigh, overdueInProgress, highInProgress, overdueHigh],
            Day);

        // The first section that matches claims the task.
        Assert.Equal([overdueHigh.Id, overdueInProgress.Id], sections.Overdue.Select(item => item.Id));
        Assert.Equal([dueTodayHigh.Id], sections.DueToday.Select(item => item.Id));
        Assert.Equal([highInProgress.Id], sections.HighPriority.Select(item => item.Id));
        Assert.Equal([plainInProgress.Id], sections.InProgress.Select(item => item.Id));

        var all = sections.Overdue
            .Concat(sections.DueToday)
            .Concat(sections.HighPriority)
            .Concat(sections.InProgress)
            .Select(item => item.Id)
            .ToArray();
        Assert.Equal(all.Length, all.Distinct().Count());
        Assert.DoesNotContain(plain.Id, all);
    }

    [Fact]
    public void Done_and_cancelled_tasks_are_excluded_even_when_overdue_high_priority_or_in_progress_like()
    {
        var done = Task("Done", TaskStatus.Done, TaskPriority.Urgent, Day.AddDays(-5), completedAt: Now.AddDays(-1));
        var cancelled = Task("Cancelled", TaskStatus.Cancelled, TaskPriority.High, Day.AddDays(-5));

        var sections = DashboardTaskFacts.Classify([done, cancelled], Day);
        var counts = DashboardTaskFacts.Counts([done, cancelled], Day);

        Assert.Empty(sections.Overdue);
        Assert.Empty(sections.DueToday);
        Assert.Empty(sections.HighPriority);
        Assert.Empty(sections.InProgress);
        Assert.Equal(new DashboardTaskCounts(Overdue: 0, DueToday: 0, Open: 0, InProgress: 0), counts);
    }

    [Fact]
    public void Urgent_counts_as_high_priority_and_a_due_today_task_is_not_overdue()
    {
        var urgent = Task("Urgent", priority: TaskPriority.Urgent);
        var medium = Task("Medium", priority: TaskPriority.Medium);
        var dueToday = Task("Due today", priority: TaskPriority.Low, dueDate: Day);

        var sections = DashboardTaskFacts.Classify([urgent, medium, dueToday], Day);

        Assert.Equal([urgent.Id], sections.HighPriority.Select(item => item.Id));
        Assert.Equal([dueToday.Id], sections.DueToday.Select(item => item.Id));
        Assert.Empty(sections.Overdue);
    }

    [Fact]
    public void The_counts_report_overdue_due_today_and_open()
    {
        var tasks = new[]
        {
            Task("Overdue", dueDate: Day.AddDays(-1)),
            Task("Due today", dueDate: Day),
            Task("Open no date"),
            Task("In progress", TaskStatus.InProgress),
            Task("Done", TaskStatus.Done, dueDate: Day.AddDays(-3)),
            Task("Cancelled", TaskStatus.Cancelled, dueDate: Day),
        };

        var counts = DashboardTaskFacts.Counts(tasks, Day);

        Assert.Equal(new DashboardTaskCounts(Overdue: 1, DueToday: 1, Open: 4, InProgress: 1), counts);
    }

    [Fact]
    public void The_in_progress_count_includes_overdue_and_high_priority_in_progress_tasks()
    {
        var tasks = new[]
        {
            Task("Overdue in progress", TaskStatus.InProgress, dueDate: Day.AddDays(-2)),
            Task("Due today in progress", TaskStatus.InProgress, dueDate: Day),
            Task("High in progress", TaskStatus.InProgress, priority: TaskPriority.High),
            Task("Plain in progress", TaskStatus.InProgress),
            Task("Todo overdue", dueDate: Day.AddDays(-1)),
            Task("Todo high", priority: TaskPriority.Urgent),
            Task("Done in progress look-alike", TaskStatus.Done, completedAt: Now.AddDays(-1)),
            Task("Cancelled", TaskStatus.Cancelled),
        };

        var counts = DashboardTaskFacts.Counts(tasks, Day);

        // The sections list the first three elsewhere (overdue, due today, high priority), but the
        // count is every in-progress task: Todo, Done and Cancelled are not counted.
        Assert.Equal(4, counts.InProgress);
    }

    [Fact]
    public void In_progress_tasks_are_every_in_progress_task_in_the_fixed_order()
    {
        var noDue = Task("No due date", TaskStatus.InProgress, TaskPriority.Urgent);
        var laterHigh = Task("Later high", TaskStatus.InProgress, TaskPriority.High, Day.AddDays(2));
        var laterLow = Task("Later low", TaskStatus.InProgress, TaskPriority.Low, Day.AddDays(2));
        var overdue = Task("Overdue", TaskStatus.InProgress, TaskPriority.Low, Day.AddDays(-1));
        var todo = Task("Todo", dueDate: Day.AddDays(-5));
        var done = Task("Done", TaskStatus.Done, completedAt: Now.AddDays(-1));
        var cancelled = Task("Cancelled", TaskStatus.Cancelled);

        var items = DashboardTaskFacts.InProgressTasks(
            [noDue, laterLow, todo, overdue, done, laterHigh, cancelled]);

        // Due date first, no due date last; then priority descending; then id.
        Assert.Equal([overdue.Id, laterHigh.Id, laterLow.Id, noDue.Id], items.Select(item => item.Id));
        Assert.All(items, item => Assert.Equal(TaskStatus.InProgress, item.Status));
    }

    [Fact]
    public void In_progress_tasks_break_ties_by_id()
    {
        var first = Task("First", TaskStatus.InProgress, TaskPriority.Medium, Day);
        var second = Task("Second", TaskStatus.InProgress, TaskPriority.Medium, Day);
        var expected = new[] { first, second }.OrderBy(task => task.Id).Select(task => task.Id).ToArray();

        var items = DashboardTaskFacts.InProgressTasks([second, first]);

        Assert.Equal(expected, items.Select(item => item.Id));
    }

    [Fact]
    public void In_progress_tasks_are_limited_to_twenty()
    {
        var tasks = Enumerable.Range(0, 25)
            .Select(index => Task($"Task {index}", TaskStatus.InProgress, dueDate: Day.AddDays(index)))
            .ToArray();

        var items = DashboardTaskFacts.InProgressTasks(tasks);

        Assert.Equal(DashboardTaskFacts.InProgressLimit, items.Count);
        Assert.Equal(20, items.Count);
        // The earliest due dates survive the cut.
        Assert.Equal(
            tasks.OrderBy(task => task.DueDate).Take(20).Select(task => task.Id),
            items.Select(item => item.Id));
    }

    [Fact]
    public void Facts_bundles_the_sections_the_counts_and_the_in_progress_list()
    {
        var overdueInProgress = Task("Overdue in progress", TaskStatus.InProgress, dueDate: Day.AddDays(-1));
        var overdueHigh = Task("Overdue high", priority: TaskPriority.Urgent, dueDate: Day.AddDays(-1));
        var plainInProgress = Task("Plain in progress", TaskStatus.InProgress);

        var facts = DashboardTaskFacts.Facts([overdueInProgress, overdueHigh, plainInProgress], Day);

        Assert.Equal([overdueHigh.Id, overdueInProgress.Id], facts.Sections.Overdue.Select(item => item.Id));
        Assert.Equal([plainInProgress.Id], facts.Sections.InProgress.Select(item => item.Id));
        Assert.Equal(2, facts.Counts.InProgress);
        Assert.Equal(
            [overdueInProgress.Id, plainInProgress.Id],
            facts.InProgressTasks.Select(item => item.Id));
    }

    [Fact]
    public void An_item_carries_the_list_fields_only()
    {
        var task = Task("Pay rent", TaskStatus.InProgress, TaskPriority.High, Day.AddDays(3));

        var item = DashboardTaskFacts.ToItem(task);

        Assert.Equal(new DashboardTaskItem(task.Id, "Pay rent", TaskPriority.High, Day.AddDays(3), TaskStatus.InProgress), item);
    }
}
