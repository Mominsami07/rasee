namespace PersonalExecutive.Domain.Dashboard;

/// <summary>
/// One change the AI plan proposes for one task (D-014), applied only when the user approves it.
/// <para>
/// <see cref="Kind"/> is one of <see cref="PlanSuggestionKinds"/> and <see cref="Value"/> is what it
/// would set (a priority name, a <c>yyyy-MM-dd</c> due date or <c>InProgress</c>).
/// <see cref="TaskId"/> is the real task Guid: the model only ever saw a short reference
/// (<c>T1</c>), which the server resolved. <see cref="ErrorCode"/> is a short code
/// (<c>task_not_found</c>, <c>invalid_value</c>) of a failed approve, never a raw message.
/// </para>
/// </summary>
public sealed class PlanSuggestion
{
    public Guid Id { get; set; }

    public Guid PlanId { get; set; }

    public DailyPlan? Plan { get; set; }

    /// <summary>One of <see cref="PlanSuggestionKinds"/>.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>The task it would change.</summary>
    public Guid TaskId { get; set; }

    /// <summary>The value it would set (validated when the plan was parsed).</summary>
    public string Value { get; set; } = string.Empty;

    /// <summary>The model's reason, untrusted text, shown as the AI's suggestion.</summary>
    public string Reason { get; set; } = string.Empty;

    public PlanSuggestionStatus Status { get; set; }

    /// <summary>A short failure code of an approve (<c>task_not_found</c>, <c>invalid_value</c>).</summary>
    public string? ErrorCode { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>When it was decided (approved, failed, rejected or superseded); null while open.</summary>
    public DateTimeOffset? DecidedAtUtc { get; set; }
}
