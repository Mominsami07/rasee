using PersonalExecutive.Domain.Tasks;

namespace PersonalExecutive.UnitTests.Tasks;

public sealed class TaskItemTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 30, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(TaskStatus.Done)]
    [InlineData(TaskStatus.Todo)]
    [InlineData(TaskStatus.InProgress)]
    [InlineData(TaskStatus.Cancelled)]
    public void Setting_done_sets_completed_and_any_other_status_clears_it(TaskStatus status)
    {
        var task = new TaskItem { Status = TaskStatus.Todo };

        task.SetStatus(status, Now);

        Assert.Equal(status, task.Status);
        if (status == TaskStatus.Done)
        {
            Assert.Equal(Now, task.CompletedAtUtc);
        }
        else
        {
            Assert.Null(task.CompletedAtUtc);
        }
    }

    [Fact]
    public void Leaving_done_clears_the_completion_time()
    {
        var task = new TaskItem();
        task.SetStatus(TaskStatus.Done, Now);
        Assert.Equal(Now, task.CompletedAtUtc);

        task.SetStatus(TaskStatus.InProgress, Now.AddDays(1));
        Assert.Null(task.CompletedAtUtc);
    }

    [Fact]
    public void MarkUpdated_stamps_the_update_time()
    {
        var task = new TaskItem();

        task.MarkUpdated(Now);

        Assert.Equal(Now, task.UpdatedAtUtc);
    }

    [Theory]
    // A due date yesterday is overdue for an open task.
    [InlineData("2026-12-07", TaskStatus.Todo, true)]
    [InlineData("2026-12-07", TaskStatus.InProgress, true)]
    // Today is not overdue yet.
    [InlineData("2026-12-08", TaskStatus.Todo, false)]
    // Future dates are not overdue.
    [InlineData("2026-12-09", TaskStatus.Todo, false)]
    // Finished work is never overdue.
    [InlineData("2026-12-07", TaskStatus.Done, false)]
    [InlineData("2026-12-07", TaskStatus.Cancelled, false)]
    public void Overdue_depends_on_the_due_date_status_and_today(string dueDate, TaskStatus status, bool expected)
    {
        var task = new TaskItem { DueDate = DateOnly.Parse(dueDate, System.Globalization.CultureInfo.InvariantCulture), Status = status };

        Assert.Equal(expected, task.IsOverdue(new DateOnly(2026, 12, 8)));
    }

    [Fact]
    public void A_task_without_a_due_date_is_never_overdue()
    {
        var task = new TaskItem { DueDate = null, Status = TaskStatus.Todo };

        Assert.False(task.IsOverdue(new DateOnly(2026, 12, 8)));
    }

    [Fact]
    public void Overdue_flips_at_midnight_in_the_users_time_zone()
    {
        // 23:59:59 UTC on 2026-12-08 is still 12-08 in Berlin: a task due 12-07 is overdue.
        var berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        var task = new TaskItem { DueDate = new DateOnly(2026, 12, 7), Status = TaskStatus.Todo };

        var beforeMidnight = new PersonalExecutive.Application.Common.SystemClock(
            new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 23, 59, 59, TimeSpan.Zero)), berlin);
        // 23:00 UTC on 12-08 is already 12-09 in Berlin (UTC+1): still overdue, the date moved on.
        var afterUTCMidnight = new PersonalExecutive.Application.Common.SystemClock(
            new FakeTimeProvider(new DateTimeOffset(2026, 12, 9, 0, 0, 1, TimeSpan.Zero)), berlin);

        Assert.True(task.IsOverdue(beforeMidnight.Today));
        Assert.True(task.IsOverdue(afterUTCMidnight.Today));

        // A task due "today" in Berlin stops being overdue when the zone's date advances, which
        // happens at 23:00 UTC:
        var dueToday = new TaskItem { DueDate = new DateOnly(2026, 12, 8), Status = TaskStatus.Todo };
        var justBeforeBerlinMidnight = new PersonalExecutive.Application.Common.SystemClock(
            new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 22, 59, 59, TimeSpan.Zero)), berlin);
        var justAfterBerlinMidnight = new PersonalExecutive.Application.Common.SystemClock(
            new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 23, 0, 1, TimeSpan.Zero)), berlin);

        Assert.False(dueToday.IsOverdue(justBeforeBerlinMidnight.Today));
        Assert.True(dueToday.IsOverdue(justAfterBerlinMidnight.Today));
    }
}
