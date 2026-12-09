using PersonalExecutive.Application.Assistant;
using PersonalExecutive.Application.Dashboard;
using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Domain.Dashboard;
using PersonalExecutive.Domain.Tasks;

namespace PersonalExecutive.UnitTests.Dashboard;

/// <summary>
/// Scripted <see cref="IAiProvider"/> for planning tests: it returns the queued answers (or the
/// queued failures) and keeps every request, so a test can assert what the prompt contained
/// (and what it did not). It never uses the network.
/// </summary>
internal sealed class PlanFakeAiProvider : IAiProvider
{
    private readonly Queue<Func<AiResponse>> _script = new();

    public List<AiRequest> Requests { get; } = [];

    public AiProviderStatus Status { get; set; } = new(true, "subq-savant-1.4", null);

    public PlanFakeAiProvider Respond(string content)
    {
        _script.Enqueue(() => new AiResponse(content, [], "stop", new AiUsage(10, 2, 0)));
        return this;
    }

    public PlanFakeAiProvider Fail(AiProviderFailureKind kind)
    {
        _script.Enqueue(() => throw new AiProviderException(kind, AiProviderException.MessageFor(kind)));
        return this;
    }

    public Task<AiResponse> CompleteAsync(AiRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        if (_script.Count == 0)
        {
            throw new InvalidOperationException("The fake AI provider has no queued reply.");
        }

        return Task.FromResult(_script.Dequeue()());
    }
}

/// <summary>In-memory <see cref="IDailyPlanRepository"/>: the same conditional transitions as the real one, single-threaded.</summary>
internal sealed class FakeDailyPlanRepository : IDailyPlanRepository
{
    public List<DailyPlan> Plans { get; } = [];

    public List<PlanSuggestion> Suggestions { get; } = [];

    public int SaveCount { get; private set; }

    public Task AddAsync(DailyPlan plan, CancellationToken cancellationToken)
    {
        Plans.Add(plan);
        Suggestions.AddRange(plan.Suggestions);
        return Task.CompletedTask;
    }

    public Task<DailyPlan?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var plan = Plans.FirstOrDefault(item => item.Id == id);
        if (plan is not null)
        {
            plan.Suggestions.Clear();
            plan.Suggestions.AddRange(Suggestions.Where(suggestion => suggestion.PlanId == id));
        }

        return Task.FromResult(plan);
    }

    public Task<DailyPlan?> GetLatestAsync(DateOnly date, CancellationToken cancellationToken) =>
        Task.FromResult(Plans.Where(plan => plan.Date == date).OrderByDescending(plan => plan.CreatedAtUtc).FirstOrDefault());

    public Task<PlanSuggestion?> GetSuggestionAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Suggestions.FirstOrDefault(suggestion => suggestion.Id == id));

    public Task<bool> TryTransitionSuggestionAsync(
        Guid id,
        PlanSuggestionStatus expected,
        PlanSuggestionStatus next,
        DateTimeOffset now,
        bool stampDecision,
        CancellationToken cancellationToken)
    {
        var suggestion = Suggestions.FirstOrDefault(item => item.Id == id && item.Status == expected);
        if (suggestion is null)
        {
            return Task.FromResult(false);
        }

        suggestion.Status = next;
        if (stampDecision)
        {
            suggestion.DecidedAtUtc = now;
        }

        return Task.FromResult(true);
    }

    public Task SetSuggestionOutcomeAsync(
        Guid id,
        PlanSuggestionStatus status,
        string? errorCode,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var suggestion = Suggestions.First(item => item.Id == id);
        suggestion.Status = status;
        suggestion.ErrorCode = errorCode;
        suggestion.DecidedAtUtc = now;
        return Task.CompletedTask;
    }

    public Task<int> SupersedeProposedSuggestionsAsync(
        DateOnly date,
        Guid exceptPlanId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var olderPlanIds = Plans.Where(plan => plan.Date == date && plan.Id != exceptPlanId).Select(plan => plan.Id).ToHashSet();
        var changed = Suggestions
            .Where(suggestion => olderPlanIds.Contains(suggestion.PlanId) && suggestion.Status == PlanSuggestionStatus.Proposed)
            .ToArray();

        foreach (var suggestion in changed)
        {
            suggestion.Status = PlanSuggestionStatus.Superseded;
            suggestion.DecidedAtUtc = now;
        }

        return Task.FromResult(changed.Length);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.CompletedTask;
    }
}

/// <summary>In-memory <see cref="ITaskRepository"/> for the real <see cref="TaskService"/> of the plan tests.</summary>
internal sealed class PlanTaskRepository : ITaskRepository
{
    public List<TaskItem> Items { get; } = [];

    public Task<(IReadOnlyList<TaskItem> Items, int TotalCount)> QueryAsync(TaskQuery query, DateOnly today, CancellationToken cancellationToken) =>
        Task.FromResult(((IReadOnlyList<TaskItem>)Items, Items.Count));

    public Task<TaskItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Items.FirstOrDefault(item => item.Id == id));

    public Task<IReadOnlyList<TaskItem>> ListAllAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TaskItem>>(Items.ToArray());

    public Task AddAsync(TaskItem task, CancellationToken cancellationToken)
    {
        Items.Add(task);
        return Task.CompletedTask;
    }

    public void Remove(TaskItem task) => Items.Remove(task);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
