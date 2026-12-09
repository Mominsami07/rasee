using Microsoft.EntityFrameworkCore;
using PersonalExecutive.Application.Dashboard;
using PersonalExecutive.Domain.Dashboard;

namespace PersonalExecutive.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF Core implementation of <see cref="IDailyPlanRepository"/>.
/// <para>
/// <see cref="TryTransitionSuggestionAsync"/> is one conditional <c>UPDATE ... WHERE id = ... AND
/// status = ...</c> executed directly in the database (<c>ExecuteUpdateAsync</c>): the database
/// decides the winner of a race, so two parallel approves cannot both claim the same suggestion
/// and the task is changed at most once per suggestion row.
/// </para>
/// </summary>
public sealed class DailyPlanRepository(AppDbContext dbContext) : IDailyPlanRepository
{
    public Task AddAsync(DailyPlan plan, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);

        // Added as a graph: the plan and its suggestions are new rows with application keys.
        return dbContext.DailyPlans.AddAsync(plan, cancellationToken).AsTask();
    }

    public Task<DailyPlan?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.DailyPlans
            .Include(plan => plan.Suggestions)
            .FirstOrDefaultAsync(plan => plan.Id == id, cancellationToken);

    public Task<DailyPlan?> GetLatestAsync(DateOnly date, CancellationToken cancellationToken) =>
        dbContext.DailyPlans
            .Include(plan => plan.Suggestions)
            .Where(plan => plan.Date == date)
            .OrderByDescending(plan => plan.CreatedAtUtc)
            .ThenByDescending(plan => plan.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<PlanSuggestion?> GetSuggestionAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.PlanSuggestions.FirstOrDefaultAsync(suggestion => suggestion.Id == id, cancellationToken);

    public async Task<bool> TryTransitionSuggestionAsync(
        Guid id,
        PlanSuggestionStatus expected,
        PlanSuggestionStatus next,
        DateTimeOffset now,
        bool stampDecision,
        CancellationToken cancellationToken)
    {
        var changed = await dbContext.PlanSuggestions
            .Where(suggestion => suggestion.Id == id && suggestion.Status == expected)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(suggestion => suggestion.Status, next)
                    .SetProperty(
                        suggestion => suggestion.DecidedAtUtc,
                        suggestion => stampDecision ? now : suggestion.DecidedAtUtc),
                cancellationToken);

        await ReloadTrackedAsync(id, cancellationToken);

        return changed == 1;
    }

    public async Task SetSuggestionOutcomeAsync(
        Guid id,
        PlanSuggestionStatus status,
        string? errorCode,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await dbContext.PlanSuggestions
            .Where(suggestion => suggestion.Id == id)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(suggestion => suggestion.Status, status)
                    .SetProperty(suggestion => suggestion.ErrorCode, errorCode)
                    .SetProperty(suggestion => suggestion.DecidedAtUtc, now),
                cancellationToken);

        await ReloadTrackedAsync(id, cancellationToken);
    }

    public async Task<int> SupersedeProposedSuggestionsAsync(
        DateOnly date,
        Guid exceptPlanId,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        await dbContext.PlanSuggestions
            .Where(suggestion =>
                suggestion.Status == PlanSuggestionStatus.Proposed
                && suggestion.PlanId != exceptPlanId
                && suggestion.Plan != null
                && suggestion.Plan.Date == date)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(suggestion => suggestion.Status, PlanSuggestionStatus.Superseded)
                    .SetProperty(suggestion => suggestion.DecidedAtUtc, now),
                cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => dbContext.SaveChangesAsync(cancellationToken);

    /// <summary>The tracked copy (if any) is stale after a direct UPDATE: never let a later save write it back.</summary>
    private async Task ReloadTrackedAsync(Guid id, CancellationToken cancellationToken)
    {
        foreach (var entry in dbContext.ChangeTracker.Entries<PlanSuggestion>().Where(entry => entry.Entity.Id == id).ToArray())
        {
            await entry.ReloadAsync(cancellationToken);
        }
    }
}
