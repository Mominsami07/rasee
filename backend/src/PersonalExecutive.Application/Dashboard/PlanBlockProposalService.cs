using System.Globalization;
using Microsoft.Extensions.Logging;
using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Domain.Calendar;

namespace PersonalExecutive.Application.Dashboard;

/// <summary>
/// Turns one stored time block of an AI daily plan into a calendar event proposal (D-016, backlog
/// B-004): the same approval-gated proposal flow as S4-03, nothing more.
/// <para>
/// This service only builds the proposal request from the stored block and hands it to
/// <see cref="ICalendarProposalService.CreateAsync(CalendarProposalRequest, string, CancellationToken, IReadOnlyDictionary{string, string[]}?, string?)"/>
/// with the source <c>planner</c> and the block's source reference: the proposal validation, the
/// conflict check and the single insert stay in that one place. The proposal is stored, never
/// approved: only the proposals page approve writes to Google, and no AI call happens here.
/// </para>
/// </summary>
public interface IPlanBlockProposalService
{
    /// <summary>
    /// <c>POST /api/dashboard/plans/{planId}/blocks/{index}/proposal</c>: stores one proposal for
    /// the block (0-based index over the stored blocks), or says why it cannot.
    /// </summary>
    Task<PlanBlockProposalResult> CreateFromBlockAsync(Guid planId, int index, CancellationToken cancellationToken);
}

/// <summary>Why a block has no new proposal (the API maps each to an HTTP status).</summary>
public enum PlanBlockProposalFailure
{
    /// <summary>No such plan, or no block with that index (404).</summary>
    NotFound,

    /// <summary>A newer plan exists for the same date (409 <c>plan_superseded</c>).</summary>
    PlanSuperseded,

    /// <summary>The block already has a proposal (409 <c>block_already_proposed</c>).</summary>
    BlockAlreadyProposed,
}

/// <summary>
/// The outcome of <see cref="IPlanBlockProposalService.CreateFromBlockAsync"/>: the new proposal,
/// or the failure. <see cref="ExistingProposalId"/> is the proposal of the block on
/// <see cref="PlanBlockProposalFailure.BlockAlreadyProposed"/> so the API can carry it in the
/// problem body.
/// </summary>
public sealed record PlanBlockProposalResult(
    CalendarProposalResponse? Response,
    PlanBlockProposalFailure? Failure,
    Guid? ExistingProposalId)
{
    public static PlanBlockProposalResult Success(CalendarProposalResponse response) => new(response, null, null);

    public static PlanBlockProposalResult NotFound() => new(null, PlanBlockProposalFailure.NotFound, null);

    public static PlanBlockProposalResult PlanSuperseded() => new(null, PlanBlockProposalFailure.PlanSuperseded, null);

    public static PlanBlockProposalResult BlockAlreadyProposed(Guid? proposalId) =>
        new(null, PlanBlockProposalFailure.BlockAlreadyProposed, proposalId);
}

/// <summary>
/// The <c>SourceRef</c> of a plan block proposal: <c>plan:{planId:N}:{index}</c> (D-016). It is the
/// link between a stored plan block and its proposal, and the unique index on it is what makes
/// "one proposal per block" true even under a race.
/// </summary>
public static class PlanBlockSourceRefs
{
    public const string Prefix = "plan";

    /// <summary>The reference of one block (the index is 0-based, as in the stored blocks).</summary>
    public static string Of(Guid planId, int index) => $"{Prefix}:{planId:N}:{index}";

    /// <summary>The reference of every block of a plan with <paramref name="blockCount"/> blocks.</summary>
    public static IReadOnlyList<string> OfPlan(Guid planId, int blockCount) =>
        Enumerable.Range(0, Math.Max(blockCount, 0)).Select(index => Of(planId, index)).ToArray();
}

/// <summary>The <see cref="IPlanBlockProposalService"/> implementation.</summary>
public sealed class PlanBlockProposalService(
    IDailyPlanRepository plans,
    ITaskRepository tasks,
    ICalendarProposalService proposals,
    ICalendarProposalRepository proposalRows,
    IClock clock,
    CalendarOptions calendarOptions,
    ILogger<PlanBlockProposalService> logger) : IPlanBlockProposalService
{
    /// <summary>The fixed description of a plan block proposal (no AI text reaches the calendar).</summary>
    public const string Description = "Planned with the Personal Executive Agent daily plan.";

    /// <summary>The summary prefix of a plan block proposal.</summary>
    public const string SummaryPrefix = "Focus: ";

    public async Task<PlanBlockProposalResult> CreateFromBlockAsync(Guid planId, int index, CancellationToken cancellationToken)
    {
        var plan = await plans.GetByIdAsync(planId, cancellationToken);
        if (plan is null)
        {
            return PlanBlockProposalResult.NotFound();
        }

        var blocks = DailyPlanJson.BlocksFromJson(plan.BlocksJson);
        if (index < 0 || index >= blocks.Count)
        {
            return PlanBlockProposalResult.NotFound();
        }

        // Only the newest plan of a date is actionable: an older one was replaced.
        var latest = await plans.GetLatestAsync(plan.Date, cancellationToken);
        if (latest is not null && latest.Id != plan.Id)
        {
            return PlanBlockProposalResult.PlanSuperseded();
        }

        var sourceRef = PlanBlockSourceRefs.Of(plan.Id, index);
        var existing = await proposalRows.GetBySourceRefAsync(sourceRef, cancellationToken);
        if (existing is not null)
        {
            return PlanBlockProposalResult.BlockAlreadyProposed(existing.Id);
        }

        var timeZone = calendarOptions.ResolveTimeZone();
        var block = blocks[index];
        var start = DashboardFreeSlots.At(plan.Date, ParseTime(block.Start), timeZone);
        var end = DashboardFreeSlots.At(plan.Date, ParseTime(block.End), timeZone);

        // A block that already began is not proposed (the field error is the API's 400).
        if (start < clock.UtcNow)
        {
            throw new ValidationException(new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                [CalendarFieldNames.Start] =
                [
                    $"The block has already started ({CalendarInstants.FormatDateTime(start)}); only a block that starts in the future can be proposed.",
                ],
            });
        }

        var task = await tasks.GetByIdAsync(block.TaskId, cancellationToken);
        var summary = Truncate(SummaryPrefix + (task?.Title ?? string.Empty), CalendarProposalLimits.SummaryMaxLength);

        // The existing proposal service: its validation (all field errors at once), its conflict
        // check and the insert that carries the source ref too. Nothing goes to Google here.
        CalendarProposalResponse created;
        try
        {
            created = await proposals.CreateAsync(
                new CalendarProposalRequest
                {
                    Summary = summary,
                    Description = Description,
                    Location = null,
                    Start = start,
                    End = end,
                },
                CalendarProposalSources.Planner,
                cancellationToken,
                sourceRef: sourceRef);
        }
        catch (UniqueConstraintViolationException)
        {
            // A parallel request stored the block's proposal first: the losing insert failed as a
            // whole (no unlinked row is left behind), and the answer is the same 409, never a 500.
            var winner = await proposalRows.GetBySourceRefAsync(sourceRef, cancellationToken);
            logger.LogInformation(
                "Plan block {Index} of plan {PlanId}: a proposal already exists (unique index).",
                index,
                planId);
            return PlanBlockProposalResult.BlockAlreadyProposed(winner?.Id);
        }

        logger.LogInformation(
            "Plan block {Index} of plan {PlanId}: proposal {ProposalId} stored.",
            index,
            planId,
            created.Id);

        return PlanBlockProposalResult.Success(created);
    }

    /// <summary>The text cut to <paramref name="maxLength"/> (the proposal limit is the contract).</summary>
    internal static string Truncate(string text, int maxLength) =>
        text.Length <= maxLength ? text : text[..maxLength];

    private static TimeOnly ParseTime(string text) =>
        TimeOnly.ParseExact(text, DailyPlanLimits.TimeFormat, CultureInfo.InvariantCulture);
}
