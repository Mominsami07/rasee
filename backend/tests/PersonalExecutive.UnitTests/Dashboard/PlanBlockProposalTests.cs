using PersonalExecutive.Application.Assistant;
using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Dashboard;
using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Domain.Calendar;
using PersonalExecutive.Domain.Dashboard;
using PersonalExecutive.Domain.Tasks;
using PersonalExecutive.UnitTests.Assistant;

namespace PersonalExecutive.UnitTests.Dashboard;

/// <summary>
/// <see cref="PlanBlockProposalService"/> (D-016): a plan block becomes one stored calendar
/// proposal through the existing proposal service, with the exact summary, description and times;
/// the 404/409/400 rules; the pass-through of the proposal validation; the proof that nothing
/// reaches Google or the AI; and the proposal link in the plan responses. No network, no database.
/// </summary>
public sealed class PlanBlockProposalTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.FromHours(1));

    private static DateOnly Today => new(2026, 12, 8);

    private static TimeZoneInfo Berlin() => CalendarTimeZone.Resolve("Europe/Berlin");

    private static FixedClock Clock() => new(Now, Today, Berlin());

    private static CalendarOptions CalendarOptionsBerlin() => new() { TimeZoneId = "Europe/Berlin" };

    private static DailyPlan Plan(Guid id, string blocks, DateOnly? date = null, DateTimeOffset? createdAt = null) =>
        new()
        {
            Id = id,
            Date = date ?? Today,
            CreatedAtUtc = createdAt ?? Now,
            Model = "subq-savant-1.4",
            Summary = "A plan.",
            BlocksJson = blocks,
            AssumptionsJson = "[]",
        };

    private static string BlockJson(Guid taskId, string start, string end, string reason = "A focus block.") =>
        $$"""{"taskId":"{{taskId}}","start":"{{start}}","end":"{{end}}","reason":"{{reason}}"}""";

    private static string BlocksJson(params string[] blocks) => $"[{string.Join(',', blocks)}]";

    private static TaskItem NewTask(string title, TaskPriority priority = TaskPriority.Medium) =>
        new()
        {
            Id = Guid.NewGuid(),
            Title = title,
            Priority = priority,
            CreatedAtUtc = Now.AddDays(-1),
            UpdatedAtUtc = Now,
        };

    /// <summary>The fakes of one test: the plan repository, the task repository, the proposal service and its rows.</summary>
    private sealed record Setup(
        FakeDailyPlanRepository Plans,
        PlanTaskRepository Tasks,
        CalendarProposalService Proposals,
        FakePlanProposalRepository ProposalRows,
        RecordingCalendarClient Calendar,
        PlanFakeAiProvider Ai,
        PlanBlockProposalService Service);

    private static Setup CreateSetup(params DailyPlan[] plans)
    {
        var planRepository = new FakeDailyPlanRepository();
        planRepository.Plans.AddRange(plans);

        var tasks = new PlanTaskRepository();
        var calendar = new RecordingCalendarClient();
        var ai = new PlanFakeAiProvider();
        var proposalRows = new FakePlanProposalRepository();
        var proposals = new CalendarProposalService(
            proposalRows,
            calendar,
            new FakeAuditLog(),
            Clock(),
            CalendarOptionsBerlin(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<CalendarProposalService>.Instance);

        var service = new PlanBlockProposalService(
            planRepository,
            tasks,
            proposals,
            proposalRows,
            Clock(),
            CalendarOptionsBerlin(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<PlanBlockProposalService>.Instance);

        return new Setup(planRepository, tasks, proposals, proposalRows, calendar, ai, service);
    }

    /// <summary>The real <see cref="DailyPlanService"/> read over the same fakes (the response link).</summary>
    private static DailyPlanService PlanService(Setup setup) =>
        new(
            new StubDashboardService(),
            setup.Tasks,
            new DailyPlanAiService(
                setup.Ai,
                new AiOptions(),
                Microsoft.Extensions.Logging.Abstractions.NullLogger<DailyPlanAiService>.Instance),
            setup.Plans,
            Clock(),
            CalendarOptionsBerlin(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<DailyPlanService>.Instance,
            memory: null,
            proposalRows: setup.ProposalRows);

    // ------------------------------------------------------------------ 1. what is built

    [Fact]
    public async Task The_proposal_has_the_exact_summary_description_times_source_and_source_ref()
    {
        var task = NewTask("Write the report");
        var planId = Guid.NewGuid();
        var setup = CreateSetup(Plan(planId, BlocksJson(BlockJson(task.Id, "11:00", "12:30"))));
        setup.Tasks.Items.Add(task);

        var result = await setup.Service.CreateFromBlockAsync(planId, 0, CancellationToken.None);

        Assert.Null(result.Failure);
        var response = result.Response!;
        Assert.Equal("Focus: Write the report", response.Summary);
        Assert.Equal("Planned with the Personal Executive Agent daily plan.", response.Description);
        Assert.Null(response.Location);
        Assert.Equal(CalendarProposalSources.Planner, response.Source);

        // 11:00 and 12:30 in Europe/Berlin on 2026-12-08, stored as UTC instants.
        var expectedStart = DashboardFreeSlots.At(Today, new TimeOnly(11, 0), Berlin());
        var expectedEnd = DashboardFreeSlots.At(Today, new TimeOnly(12, 30), Berlin());
        var stored = Assert.Single(setup.ProposalRows.Items);
        Assert.Equal(expectedStart.ToUniversalTime(), stored.Start);
        Assert.Equal(expectedEnd.ToUniversalTime(), stored.End);
        Assert.Equal("Europe/Berlin", stored.TimeZone);
        Assert.Equal(CalendarProposalSources.Planner, stored.Source);
        Assert.Equal($"plan:{planId:N}:0", stored.SourceRef);
        Assert.Equal(CalendarProposalStatus.Proposed, stored.Status);

        // Nothing was approved: no insert in the calendar client.
        Assert.Empty(setup.Calendar.Inserts);
    }

    [Fact]
    public async Task A_long_task_title_is_cut_to_the_proposal_summary_limit()
    {
        var task = NewTask(new string('x', CalendarProposalLimits.SummaryMaxLength + 50));
        var planId = Guid.NewGuid();
        var setup = CreateSetup(Plan(planId, BlocksJson(BlockJson(task.Id, "11:00", "11:30"))));
        setup.Tasks.Items.Add(task);

        var result = await setup.Service.CreateFromBlockAsync(planId, 0, CancellationToken.None);

        var summary = result.Response!.Summary;
        Assert.Equal(CalendarProposalLimits.SummaryMaxLength, summary.Length);
        Assert.StartsWith("Focus: " + new string('x', 10), summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_deleted_task_still_gives_a_proposal_with_just_the_prefix()
    {
        var planId = Guid.NewGuid();
        var setup = CreateSetup(Plan(planId, BlocksJson(BlockJson(Guid.NewGuid(), "11:00", "11:30"))));

        var result = await setup.Service.CreateFromBlockAsync(planId, 0, CancellationToken.None);

        // The proposal service trims, so the empty title leaves just the prefix.
        Assert.Equal("Focus:", result.Response!.Summary);
    }

    // ------------------------------------------------------------------ 2. 404

    [Fact]
    public async Task An_unknown_plan_is_not_found()
    {
        var setup = CreateSetup();

        var result = await setup.Service.CreateFromBlockAsync(Guid.NewGuid(), 0, CancellationToken.None);

        Assert.Equal(PlanBlockProposalFailure.NotFound, result.Failure);
        Assert.Empty(setup.ProposalRows.Items);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    [InlineData(99)]
    public async Task An_index_out_of_range_is_not_found(int index)
    {
        var planId = Guid.NewGuid();
        var setup = CreateSetup(Plan(planId, BlocksJson(BlockJson(Guid.NewGuid(), "11:00", "11:30"))));

        var result = await setup.Service.CreateFromBlockAsync(planId, index, CancellationToken.None);

        Assert.Equal(PlanBlockProposalFailure.NotFound, result.Failure);
        Assert.Empty(setup.ProposalRows.Items);
    }

    [Fact]
    public async Task A_plan_without_blocks_has_no_block_zero()
    {
        var planId = Guid.NewGuid();
        var setup = CreateSetup(Plan(planId, "[]"));

        var result = await setup.Service.CreateFromBlockAsync(planId, 0, CancellationToken.None);

        Assert.Equal(PlanBlockProposalFailure.NotFound, result.Failure);
    }

    // ------------------------------------------------------------------ 3. 409 and 400

    [Fact]
    public async Task A_plan_superseded_by_a_newer_one_for_the_same_date_is_a_conflict()
    {
        var task = NewTask("Old plan block");
        var oldPlan = Plan(Guid.NewGuid(), BlocksJson(BlockJson(task.Id, "11:00", "11:30")), createdAt: Now.AddHours(-2));
        var newPlan = Plan(Guid.NewGuid(), "[]", createdAt: Now.AddHours(-1));
        var setup = CreateSetup(oldPlan, newPlan);
        setup.Tasks.Items.Add(task);

        var result = await setup.Service.CreateFromBlockAsync(oldPlan.Id, 0, CancellationToken.None);

        Assert.Equal(PlanBlockProposalFailure.PlanSuperseded, result.Failure);
        Assert.Empty(setup.ProposalRows.Items);
    }

    [Fact]
    public async Task A_block_that_already_has_a_proposal_is_a_conflict_with_its_id()
    {
        var task = NewTask("Once only");
        var planId = Guid.NewGuid();
        var setup = CreateSetup(Plan(planId, BlocksJson(BlockJson(task.Id, "11:00", "11:30"))));
        setup.Tasks.Items.Add(task);

        var first = await setup.Service.CreateFromBlockAsync(planId, 0, CancellationToken.None);
        var second = await setup.Service.CreateFromBlockAsync(planId, 0, CancellationToken.None);

        Assert.Equal(PlanBlockProposalFailure.BlockAlreadyProposed, second.Failure);
        Assert.Equal(first.Response!.Id, second.ExistingProposalId);
        Assert.Single(setup.ProposalRows.Items);
    }

    [Fact]
    public async Task The_source_ref_is_written_in_the_same_insert_as_the_proposal()
    {
        var task = NewTask("One insert");
        var planId = Guid.NewGuid();
        var setup = CreateSetup(Plan(planId, BlocksJson(BlockJson(task.Id, "11:00", "11:30"))));
        setup.Tasks.Items.Add(task);

        var result = await setup.Service.CreateFromBlockAsync(planId, 0, CancellationToken.None);

        Assert.Null(result.Failure);
        // The insert carried the link: nothing was written afterwards to add it.
        Assert.Equal([$"plan:{planId:N}:0"], setup.ProposalRows.InsertedSourceRefs);
        var stored = Assert.Single(setup.ProposalRows.Items);
        Assert.Equal($"plan:{planId:N}:0", stored.SourceRef);
    }

    [Fact]
    public async Task A_unique_violation_on_the_insert_is_a_conflict_with_the_winners_id_and_no_extra_row()
    {
        var task = NewTask("Raced");
        var planId = Guid.NewGuid();
        var setup = CreateSetup(Plan(planId, BlocksJson(BlockJson(task.Id, "11:00", "11:30"))));
        setup.Tasks.Items.Add(task);

        var sourceRef = $"plan:{planId:N}:0";
        var winner = new CalendarEventProposal
        {
            Id = Guid.NewGuid(),
            Summary = "Focus: the winner",
            Start = DashboardFreeSlots.At(Today, new TimeOnly(11, 0), Berlin()),
            End = DashboardFreeSlots.At(Today, new TimeOnly(11, 30), Berlin()),
            TimeZone = "Europe/Berlin",
            Status = CalendarProposalStatus.Proposed,
            Source = CalendarProposalSources.Planner,
            SourceRef = sourceRef,
            CreatedAtUtc = Now,
            UpdatedAtUtc = Now,
        };

        // The parallel request stores its proposal between our read of the source ref and our insert.
        setup.ProposalRows.BeforeAdd = _ => setup.ProposalRows.Items.Add(winner);

        var result = await setup.Service.CreateFromBlockAsync(planId, 0, CancellationToken.None);

        Assert.Equal(PlanBlockProposalFailure.BlockAlreadyProposed, result.Failure);
        Assert.Equal(winner.Id, result.ExistingProposalId);
        // Only the winner's row remains: the losing insert left nothing behind.
        Assert.Same(winner, Assert.Single(setup.ProposalRows.Items));
        Assert.Single(setup.ProposalRows.Items, row => row.SourceRef == sourceRef);
    }

    [Fact]
    public async Task A_block_that_already_started_is_a_start_field_error()
    {
        var task = NewTask("Too late");
        var planId = Guid.NewGuid();
        // 09:00-09:30 is before the fixed clock (10:00).
        var setup = CreateSetup(Plan(planId, BlocksJson(BlockJson(task.Id, "09:00", "09:30"))));
        setup.Tasks.Items.Add(task);

        var exception = await Assert.ThrowsAsync<ValidationException>(() =>
            setup.Service.CreateFromBlockAsync(planId, 0, CancellationToken.None));

        Assert.Equal(["start"], exception.Errors.Keys);
        Assert.Empty(setup.ProposalRows.Items);
    }

    // ------------------------------------------------------------------ 4. validation passes through

    [Theory]
    [InlineData("23:59", "00:30")]
    [InlineData("23:00", "22:45")]
    public async Task A_validation_failure_of_the_proposal_service_passes_through_unchanged(string start, string end)
    {
        var task = NewTask("Crosses midnight");
        var planId = Guid.NewGuid();
        var setup = CreateSetup(Plan(planId, BlocksJson(BlockJson(task.Id, start, end))));
        setup.Tasks.Items.Add(task);

        var exception = await Assert.ThrowsAsync<ValidationException>(() =>
            setup.Service.CreateFromBlockAsync(planId, 0, CancellationToken.None));

        // The proposal service's own message for "end", not one of this service.
        Assert.Equal(["end"], exception.Errors.Keys);
        Assert.Equal(["End must be after the start."], exception.Errors["end"]);
        Assert.Empty(setup.ProposalRows.Items);
    }

    // ------------------------------------------------------------------ 5. no Google, no AI

    [Fact]
    public async Task CreateFromBlockAsync_calls_no_google_client_and_no_ai()
    {
        var task = NewTask("No side effects");
        var planId = Guid.NewGuid();
        var setup = CreateSetup(Plan(planId, BlocksJson(BlockJson(task.Id, "11:00", "11:30"))));
        setup.Tasks.Items.Add(task);

        await setup.Service.CreateFromBlockAsync(planId, 0, CancellationToken.None);

        // The proposal service reads the conflicts (one list), but never inserts, and the AI is never asked.
        Assert.Empty(setup.Calendar.Inserts);
        Assert.Empty(setup.Ai.Requests);
    }

    // ------------------------------------------------------------------ 6. the plan response links

    [Fact]
    public async Task The_plan_response_carries_proposal_id_and_status_for_proposed_blocks_and_null_for_the_others()
    {
        var first = NewTask("First block");
        var second = NewTask("Second block");
        var planId = Guid.NewGuid();
        var setup = CreateSetup(Plan(
            planId,
            BlocksJson(
                BlockJson(first.Id, "11:00", "11:30"),
                BlockJson(second.Id, "12:00", "12:30"))));
        setup.Tasks.Items.AddRange([first, second]);

        var created = await setup.Service.CreateFromBlockAsync(planId, 0, CancellationToken.None);

        var response = await PlanService(setup).GetAsync(planId, CancellationToken.None);

        Assert.Equal(created.Response!.Id, response!.Blocks[0].ProposalId);
        Assert.Equal(CalendarProposalStatus.Proposed, response.Blocks[0].ProposalStatus);
        Assert.Null(response.Blocks[1].ProposalId);
        Assert.Null(response.Blocks[1].ProposalStatus);
    }

    [Fact]
    public async Task An_approved_proposal_reports_its_own_status_created()
    {
        var task = NewTask("Approved block");
        var planId = Guid.NewGuid();
        var setup = CreateSetup(Plan(planId, BlocksJson(BlockJson(task.Id, "11:00", "11:30"))));
        setup.Tasks.Items.Add(task);

        var created = await setup.Service.CreateFromBlockAsync(planId, 0, CancellationToken.None);
        setup.Calendar.InsertResponse = new CalendarEvent(
            created.Response!.Id.ToString("N"),
            CalendarEvent.StatusConfirmed,
            "Focus: Approved block",
            null,
            null,
            created.Response.Start,
            created.Response.End,
            AllDay: false,
            CalendarEvent.TransparencyOpaque,
            MyResponseStatus: null,
            OrganizerSelf: true,
            HtmlLink: "https://calendar.example.test/event");

        var decision = await setup.Proposals.ApproveAsync(created.Response.Id, CancellationToken.None);
        Assert.Equal(CalendarProposalStatus.Created, decision.Response!.Status);

        var response = await PlanService(setup).GetAsync(planId, CancellationToken.None);

        Assert.Equal(created.Response.Id, response!.Blocks[0].ProposalId);
        Assert.Equal(CalendarProposalStatus.Created, response.Blocks[0].ProposalStatus);
    }

    [Fact]
    public async Task Blocks_without_a_proposal_have_no_link()
    {
        var task = NewTask("Nothing proposed");
        var planId = Guid.NewGuid();
        var setup = CreateSetup(Plan(planId, BlocksJson(BlockJson(task.Id, "11:00", "11:30"))));
        setup.Tasks.Items.Add(task);

        var response = await PlanService(setup).GetAsync(planId, CancellationToken.None);

        var block = Assert.Single(response!.Blocks);
        Assert.Null(block.ProposalId);
        Assert.Null(block.ProposalStatus);
    }

    // ------------------------------------------------------------------ fakes

    /// <summary>The briefing stub of the plan response tests (the calendar facts are not under test here).</summary>
    private sealed class StubDashboardService : IDashboardService
    {
        public Task<DashboardBriefingResponse> GetBriefingAsync(DateOnly? date, CancellationToken cancellationToken) =>
            System.Threading.Tasks.Task.FromResult(new DashboardBriefingResponse(
                date ?? Today,
                "Europe/Berlin",
                Now,
                DashboardTaskFacts.Facts([], date ?? Today),
                new DashboardCalendarFacts(DashboardCalendarStates.Ok, [], [], AllDayEventCount: 0, [])));

        public Task<DashboardSummaryResponse> GetSummaryAsync(DateOnly? date, CancellationToken cancellationToken) =>
            throw new NotSupportedException("The plan response tests never read the summary.");
    }

    /// <summary>Scriptable <see cref="ICalendarClient"/> that records its inserts (never a network call).</summary>
    private sealed class RecordingCalendarClient : ICalendarClient
    {
        public string Mode => CalendarModes.Fake;

        public List<CalendarEventInsert> Inserts { get; } = [];

        public CalendarEvent? InsertResponse { get; set; }

        public Task<IReadOnlyList<CalendarEvent>> ListEventsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
            System.Threading.Tasks.Task.FromResult<IReadOnlyList<CalendarEvent>>([]);

        public Task<CalendarEvent> InsertEventAsync(CalendarEventInsert insert, CancellationToken cancellationToken)
        {
            Inserts.Add(insert);
            return System.Threading.Tasks.Task.FromResult(
                InsertResponse
                ?? throw new InvalidOperationException("The test did not script an insert response."));
        }

        public Task<CalendarEvent?> GetEventAsync(string id, CancellationToken cancellationToken) =>
            System.Threading.Tasks.Task.FromResult<CalendarEvent?>(null);
    }

    /// <summary>
    /// In-memory <see cref="ICalendarProposalRepository"/> with the same rules as the SQL one: the
    /// single-use transition and the unique source reference (a second save of the same ref fails
    /// like the filtered unique index, and only the first row of that ref survives).
    /// </summary>
    private sealed class FakePlanProposalRepository : ICalendarProposalRepository
    {
        public List<CalendarEventProposal> Items { get; } = [];

        /// <summary>The source ref of every row as it was handed to <see cref="AddAsync"/> (the insert).</summary>
        public List<string?> InsertedSourceRefs { get; } = [];

        /// <summary>Runs inside <see cref="AddAsync"/>: lets a test play the parallel request that wins.</summary>
        public Action<CalendarEventProposal>? BeforeAdd { get; set; }

        public Task AddAsync(CalendarEventProposal proposal, CancellationToken cancellationToken)
        {
            BeforeAdd?.Invoke(proposal);
            InsertedSourceRefs.Add(proposal.SourceRef);
            Items.Add(proposal);
            return System.Threading.Tasks.Task.CompletedTask;
        }

        public Task<CalendarEventProposal?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            System.Threading.Tasks.Task.FromResult(Items.FirstOrDefault(item => item.Id == id));

        public Task<IReadOnlyList<CalendarEventProposal>> ListAsync(CalendarProposalStatus? status, CancellationToken cancellationToken) =>
            System.Threading.Tasks.Task.FromResult<IReadOnlyList<CalendarEventProposal>>(
                Items.Where(item => status == null || item.Status == status).ToArray());

        public Task<CalendarEventProposal?> GetBySourceRefAsync(string sourceRef, CancellationToken cancellationToken) =>
            System.Threading.Tasks.Task.FromResult(Items.FirstOrDefault(item => item.SourceRef == sourceRef));

        public Task<IReadOnlyList<CalendarEventProposal>> ListBySourceRefsAsync(
            IReadOnlyCollection<string> sourceRefs,
            CancellationToken cancellationToken) =>
            System.Threading.Tasks.Task.FromResult<IReadOnlyList<CalendarEventProposal>>(
                Items.Where(item => item.SourceRef != null && sourceRefs.Contains(item.SourceRef)).ToArray());

        public Task<bool> TryTransitionAsync(
            Guid id,
            CalendarProposalStatus expected,
            CalendarProposalStatus next,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            var item = Items.FirstOrDefault(candidate => candidate.Id == id && candidate.Status == expected);
            if (item is null)
            {
                return System.Threading.Tasks.Task.FromResult(false);
            }

            item.Status = next;
            item.UpdatedAtUtc = now;
            return System.Threading.Tasks.Task.FromResult(true);
        }

        public Task SetOutcomeAsync(
            Guid id,
            CalendarProposalStatus status,
            string? googleEventId,
            string? htmlLink,
            string? errorCode,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            var item = Items.Single(candidate => candidate.Id == id);
            item.Status = status;
            item.GoogleEventId = googleEventId;
            item.HtmlLink = htmlLink;
            item.ErrorCode = errorCode;
            item.UpdatedAtUtc = now;
            return System.Threading.Tasks.Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            // The insert is the whole write: a duplicate source ref is rejected like the index,
            // and the rejected (newest) row is not stored.
            foreach (var group in Items
                         .Where(item => item.SourceRef is not null)
                         .GroupBy(item => item.SourceRef, StringComparer.Ordinal)
                         .Where(group => group.Count() > 1))
            {
                Items.Remove(group.Last());
                return System.Threading.Tasks.Task.FromException(new UniqueConstraintViolationException("ux_calendar_event_proposals_source_ref"));
            }

            return System.Threading.Tasks.Task.CompletedTask;
        }
    }
}
