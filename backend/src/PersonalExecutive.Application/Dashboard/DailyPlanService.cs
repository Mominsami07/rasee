using System.Globalization;
using Microsoft.Extensions.Logging;
using PersonalExecutive.Application.Assistant;
using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Memory;
using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Domain.Calendar;
using PersonalExecutive.Domain.Dashboard;
using PersonalExecutive.Domain.Tasks;

namespace PersonalExecutive.Application.Dashboard;

/// <summary>
/// The AI daily plan (D-014): generate one plan for a date, and read it back.
/// <para>
/// One request is exactly <b>one model call without tools</b> over the briefing facts of that
/// date: the calendar goes in as times only (free slots, busy intervals, all-day count, state)
/// and the open tasks as short references (<c>T1</c>..) whose Guids stay on the server. The
/// strict parser may drop items (they are counted) but an unreadable answer is a
/// <see cref="DailyPlanAnswerException"/> and <b>nothing is stored</b>.
/// </para>
/// <para>
/// A stored plan is advice: its suggestions are <c>Proposed</c> until the user approves them
/// (<see cref="IPlanSuggestionService"/>). Generating a plan for a date supersedes the still
/// proposed suggestions of the earlier plans for that date, so only the newest plan is actionable.
/// </para>
/// </summary>
public interface IDailyPlanService
{
    /// <summary><c>POST /api/dashboard/plans</c>: the one AI call, then store the plan and its suggestions.</summary>
    Task<DailyPlanResponse> GenerateAsync(
        CreateDailyPlanRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null);

    /// <summary><c>GET /api/dashboard/plans/latest?date=</c>: the newest plan of the date, or null (404).</summary>
    Task<DailyPlanResponse?> GetLatestAsync(DateOnly date, CancellationToken cancellationToken);

    /// <summary><c>GET /api/dashboard/plans/{id}</c>: one stored plan, or null (404).</summary>
    Task<DailyPlanResponse?> GetAsync(Guid id, CancellationToken cancellationToken);
}

/// <summary>The <see cref="IDailyPlanService"/> implementation.</summary>
public sealed class DailyPlanService(
    IDashboardService dashboard,
    ITaskRepository taskRepository,
    DailyPlanAiService planAi,
    IDailyPlanRepository plans,
    IClock clock,
    CalendarOptions calendarOptions,
    ILogger<DailyPlanService> logger,
    IMemoryService? memory = null,
    ICalendarProposalRepository? proposalRows = null) : IDailyPlanService
{
    public async Task<DailyPlanResponse> GenerateAsync(
        CreateDailyPlanRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        var timeZone = calendarOptions.ResolveTimeZone();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.UtcNow, timeZone).DateTime);

        // The date is validated first (a past date or a bad date is a 400 with the field error),
        // so no AI call is ever made for a day that cannot be planned.
        var day = DailyPlanValidators.ValidatePlanDate(request.Date, today, bindingErrors);

        // a. The facts: the S5-01 briefing (never fails because of Google: a calendar problem is
        //    its state, not an error).
        var briefing = await dashboard.GetBriefingAsync(day, cancellationToken);

        // b. The open tasks as T1..Tn (at most 40): the reference map stays on the server.
        var taskRefs = DailyPlanTaskRefs.Select(await taskRepository.ListAllAsync(cancellationToken), day);

        // The saved notes, read once per plan: the prompt keeps only preferences and routines.
        var memoryItems = memory is null
            ? null
            : await memory.ListAllAsync(cancellationToken);

        var input = new DailyPlanInput(
            day,
            briefing.TimeZone,
            timeZone,
            briefing.Calendar.FreeSlots,
            briefing.Calendar.Busy,
            briefing.Calendar.AllDayEventCount,
            briefing.Calendar.State,
            taskRefs,
            memoryItems);

        // c. and d. The one call, then the strict parse: an unreadable answer is a 502 and stores nothing.
        var answer = await planAi.CompleteAsync(input, cancellationToken);
        var parsed = DailyPlanParser.Parse(answer, input);

        // e. Store the plan and its suggestions, then supersede the older open ones of that date.
        var now = clock.UtcNow;
        var plan = new DailyPlan
        {
            Id = Guid.NewGuid(),
            Date = day,
            CreatedAtUtc = now,
            Model = planAi.Model,
            Summary = parsed.Summary,
            BlocksJson = DailyPlanJson.BlocksToJson(
                parsed.Blocks.Select(block => new StoredPlanBlock(
                    TaskOf(taskRefs, block.TaskRefNumber).Task.Id,
                    block.Start.ToString(DailyPlanLimits.TimeFormat, CultureInfo.InvariantCulture),
                    block.End.ToString(DailyPlanLimits.TimeFormat, CultureInfo.InvariantCulture),
                    block.Reason))),
            AssumptionsJson = DailyPlanJson.AssumptionsToJson(parsed.Assumptions),
            DroppedCount = parsed.DroppedCount,
        };

        foreach (var suggestion in parsed.Suggestions)
        {
            plan.Suggestions.Add(new PlanSuggestion
            {
                Id = Guid.NewGuid(),
                PlanId = plan.Id,
                Kind = suggestion.Kind,
                TaskId = TaskOf(taskRefs, suggestion.TaskRefNumber).Task.Id,
                Value = suggestion.Value,
                Reason = suggestion.Reason,
                Status = PlanSuggestionStatus.Proposed,
                CreatedAtUtc = now,
            });
        }

        await plans.AddAsync(plan, cancellationToken);
        await plans.SaveChangesAsync(cancellationToken);

        var superseded = await plans.SupersedeProposedSuggestionsAsync(day, plan.Id, now, cancellationToken);

        logger.LogInformation(
            "Daily plan {PlanId} stored for {Date}: {BlockCount} block(s), {SuggestionCount} suggestion(s), {DroppedCount} dropped, {SupersededCount} older suggestion(s) superseded.",
            plan.Id,
            day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            parsed.Blocks.Count,
            plan.Suggestions.Count,
            parsed.DroppedCount,
            superseded);

        // f. The response, with the briefing it was built from.
        return ToResponse(
            plan,
            briefing,
            timeZone,
            await TitlesAsync(cancellationToken),
            await ProposalLinksAsync(plan, cancellationToken));
    }

    public async Task<DailyPlanResponse?> GetLatestAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var timeZone = calendarOptions.ResolveTimeZone();

        var plan = await plans.GetLatestAsync(date, cancellationToken);
        return plan is null
            ? null
            : ToResponse(
                plan,
                await dashboard.GetBriefingAsync(date, cancellationToken),
                timeZone,
                await TitlesAsync(cancellationToken),
                await ProposalLinksAsync(plan, cancellationToken));
    }

    public async Task<DailyPlanResponse?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var plan = await plans.GetByIdAsync(id, cancellationToken);
        if (plan is null)
        {
            return null;
        }

        var timeZone = calendarOptions.ResolveTimeZone();
        return ToResponse(
            plan,
            await dashboard.GetBriefingAsync(plan.Date, cancellationToken),
            timeZone,
            await TitlesAsync(cancellationToken),
            await ProposalLinksAsync(plan, cancellationToken));
    }

    private static DailyPlanTaskRef TaskOf(IReadOnlyList<DailyPlanTaskRef> tasks, int number) =>
        tasks.First(task => task.Number == number);

    /// <summary>The current title of every task, by id (a deleted task keeps an empty title).</summary>
    private async Task<IReadOnlyDictionary<Guid, string>> TitlesAsync(CancellationToken cancellationToken)
    {
        var all = await taskRepository.ListAllAsync(cancellationToken);
        return all.ToDictionary(task => task.Id, task => task.Title);
    }

    private static string TitleOf(IReadOnlyDictionary<Guid, string> titles, Guid taskId) =>
        titles.TryGetValue(taskId, out var title) ? title : string.Empty;

    /// <summary>
    /// The proposal of each block of a plan, by source reference, read in one query (D-016): the
    /// empty map when no block has one (or when the service was built without the repository).
    /// </summary>
    private async Task<IReadOnlyDictionary<string, CalendarEventProposal>> ProposalLinksAsync(
        DailyPlan plan,
        CancellationToken cancellationToken)
    {
        if (proposalRows is null)
        {
            return new Dictionary<string, CalendarEventProposal>(StringComparer.Ordinal);
        }

        var refs = PlanBlockSourceRefs.OfPlan(plan.Id, DailyPlanJson.BlocksFromJson(plan.BlocksJson).Count);
        var rows = await proposalRows.ListBySourceRefsAsync(refs, cancellationToken);
        return rows
            .Where(row => row.SourceRef is not null)
            .ToDictionary(row => row.SourceRef!, row => row, StringComparer.Ordinal);
    }

    /// <summary>A stored plan as the API returns it, with the briefing facts it was built from.</summary>
    internal static DailyPlanResponse ToResponse(
        DailyPlan plan,
        DashboardBriefingResponse facts,
        TimeZoneInfo timeZone,
        IReadOnlyDictionary<Guid, string> titles,
        IReadOnlyDictionary<string, CalendarEventProposal>? proposalLinks = null)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var links = proposalLinks ?? new Dictionary<string, CalendarEventProposal>(StringComparer.Ordinal);
        var blocks = DailyPlanJson.BlocksFromJson(plan.BlocksJson)
            .Select((block, index) =>
            {
                var proposal = links.GetValueOrDefault(PlanBlockSourceRefs.Of(plan.Id, index));
                return new DailyPlanBlockResponse(
                    block.TaskId,
                    TitleOf(titles, block.TaskId),
                    DashboardFreeSlots.At(plan.Date, ParseTime(block.Start), timeZone),
                    DashboardFreeSlots.At(plan.Date, ParseTime(block.End), timeZone),
                    block.Reason,
                    proposal?.Id,
                    proposal?.Status);
            })
            .ToArray();

        return new DailyPlanResponse(
            plan.Id,
            plan.Date,
            facts.TimeZone,
            plan.Model,
            plan.Summary,
            blocks,
            plan.Suggestions
                .OrderBy(suggestion => suggestion.CreatedAtUtc)
                .ThenBy(suggestion => suggestion.Id)
                .Select(suggestion => new PlanSuggestionResponse(
                    suggestion.Id,
                    suggestion.Kind,
                    suggestion.TaskId,
                    TitleOf(titles, suggestion.TaskId),
                    suggestion.Value,
                    suggestion.Reason,
                    suggestion.Status))
                .ToArray(),
            DailyPlanJson.AssumptionsFromJson(plan.AssumptionsJson),
            plan.DroppedCount,
            facts);
    }

    private static TimeOnly ParseTime(string text) =>
        TimeOnly.ParseExact(text, DailyPlanLimits.TimeFormat, CultureInfo.InvariantCulture);
}
