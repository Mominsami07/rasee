using PersonalExecutive.Domain.Calendar;
using PersonalExecutive.Domain.Dashboard;

namespace PersonalExecutive.Application.Dashboard;

// Request and response DTOs of the AI planning endpoints (D-014), camelCase on the wire. The
// request class is mutable with init setters so JsonBodyReader can bind it field by field.

/// <summary>Body of <c>POST /api/dashboard/plans</c>: the optional date (default today).</summary>
public sealed class CreateDailyPlanRequest
{
    /// <summary><c>yyyy-MM-dd</c>; a past date is a field error.</summary>
    public string? Date { get; init; }
}

/// <summary>
/// One kept time block as the API returns it: the task it is for, the wall-clock time range and
/// the reason. <see cref="Start"/> and <see cref="End"/> are RFC3339 instants with the planning
/// zone's offset (for example <c>2026-12-08T09:00:00+01:00</c>).
/// <para>
/// <see cref="ProposalId"/> and <see cref="ProposalStatus"/> link the block to its calendar
/// proposal (D-016), both null while the block has none: the status is the proposal's own
/// (<c>proposed</c>, <c>created</c>, <c>rejected</c>, ...), never a guess.
/// </para>
/// </summary>
public sealed record DailyPlanBlockResponse(
    Guid TaskId,
    string TaskTitle,
    DateTimeOffset Start,
    DateTimeOffset End,
    string Reason,
    Guid? ProposalId,
    CalendarProposalStatus? ProposalStatus);

/// <summary>One plan suggestion as the API returns it (the decision fields once it is decided).</summary>
public sealed record PlanSuggestionResponse(
    Guid Id,
    string Kind,
    Guid TaskId,
    string TaskTitle,
    string Value,
    string Reason,
    PlanSuggestionStatus Status);

/// <summary>
/// <c>POST /api/dashboard/plans</c>, <c>GET .../plans/latest</c> and <c>GET .../plans/{id}</c>:
/// the stored plan (its AI text is a suggestion, never a fact) and the briefing facts it was
/// built from (<see cref="Facts"/>, labelled "From your data" by the UI).
/// </summary>
public sealed record DailyPlanResponse(
    Guid Id,
    DateOnly Date,
    string TimeZone,
    string Model,
    string Summary,
    IReadOnlyList<DailyPlanBlockResponse> Blocks,
    IReadOnlyList<PlanSuggestionResponse> Suggestions,
    IReadOnlyList<string> Assumptions,
    int DroppedCount,
    DashboardBriefingResponse Facts);

/// <summary>The outcome of an approve or reject call: the suggestion's state and an honest message.</summary>
public sealed record PlanSuggestionDecisionResponse(
    Guid Id,
    PlanSuggestionStatus Status,
    string? ErrorCode,
    string Message);

/// <summary>The outcome of one decision: the response, or why there is none.</summary>
public sealed record PlanSuggestionDecisionResult(
    PlanSuggestionDecisionResponse? Response,
    PlanSuggestionFailure? Failure)
{
    public static PlanSuggestionDecisionResult Success(PlanSuggestionDecisionResponse response) => new(response, null);

    public static PlanSuggestionDecisionResult Fail(PlanSuggestionFailure failure) => new(null, failure);
}

/// <summary>Why a decision has no response (the API maps each to an HTTP status).</summary>
public enum PlanSuggestionFailure
{
    /// <summary>No suggestion with that id (404).</summary>
    NotFound,

    /// <summary>Not proposed any more: already decided or superseded (409).</summary>
    NotProposed,
}
