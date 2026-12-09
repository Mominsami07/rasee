using PersonalExecutive.Domain.Dashboard;

namespace PersonalExecutive.Application.Dashboard;

/// <summary>
/// Persistence port for <see cref="DailyPlan"/> and <see cref="PlanSuggestion"/> rows (EF Core in
/// Infrastructure).
/// <para>
/// <see cref="TryTransitionSuggestionAsync"/> is the single-use gate of an approval (D-011's rule
/// reused by D-014): it changes a suggestion only if its current status is the expected one, in
/// one atomic statement, so a second approve (or an approve after a reject or a supersede, even
/// from two parallel requests) changes nothing and the task is changed at most once per
/// suggestion.
/// </para>
/// </summary>
public interface IDailyPlanRepository
{
    Task AddAsync(DailyPlan plan, CancellationToken cancellationToken);

    Task<DailyPlan?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The newest plan of a date, or null.</summary>
    Task<DailyPlan?> GetLatestAsync(DateOnly date, CancellationToken cancellationToken);

    Task<PlanSuggestion?> GetSuggestionAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Atomically moves one suggestion from <paramref name="expected"/> to <paramref name="next"/>
    /// and stamps <paramref name="now"/> (also as the decision time when
    /// <paramref name="stampDecision"/> is true); returns false when it was no longer in
    /// <paramref name="expected"/> (already decided, superseded or not found).
    /// </summary>
    Task<bool> TryTransitionSuggestionAsync(
        Guid id,
        PlanSuggestionStatus expected,
        PlanSuggestionStatus next,
        DateTimeOffset now,
        bool stampDecision,
        CancellationToken cancellationToken);

    /// <summary>
    /// Stores the outcome of a claimed approve: the final status and a short error code (null when
    /// applied).
    /// </summary>
    Task SetSuggestionOutcomeAsync(
        Guid id,
        PlanSuggestionStatus status,
        string? errorCode,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Marks every still-proposed suggestion of the earlier plans for a date as superseded (a new
    /// plan for that date replaced them). Decided suggestions (applied, failed, rejected) are not
    /// touched. Returns how many rows changed.
    /// </summary>
    Task<int> SupersedeProposedSuggestionsAsync(DateOnly date, Guid exceptPlanId, DateTimeOffset now, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
