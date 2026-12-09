namespace PersonalExecutive.Domain.Dashboard;

/// <summary>
/// Lifecycle of one <see cref="PlanSuggestion"/> (stored as a string). The same single-use rule as
/// an email draft or a calendar proposal approval (D-011, reused by D-014):
/// <para>
/// <c>Proposed</c> → <c>Approving</c> (an atomic conditional update, claimed before the task
/// service is called) → <c>Applied</c> (the task service returned success) or <c>Failed</c> (the
/// task was gone, or the change was invalid). <c>Proposed</c> → <c>Rejected</c> (the user said no)
/// and <c>Proposed</c> → <c>Superseded</c> (a newer plan for the same date was generated). A
/// claimed suggestion never changes twice, so a second approve applies nothing.
/// </para>
/// </summary>
public enum PlanSuggestionStatus
{
    /// <summary>The AI proposed it; nothing was changed in the tasks.</summary>
    Proposed,

    /// <summary>One approve request claimed it and is applying it right now.</summary>
    Approving,

    /// <summary>The task service applied it (the task really changed).</summary>
    Applied,

    /// <summary>It could not be applied: the task is gone or the value was invalid.</summary>
    Failed,

    /// <summary>The user rejected it; nothing was changed.</summary>
    Rejected,

    /// <summary>A newer plan for the same date replaced it; nothing was changed.</summary>
    Superseded,
}

/// <summary>The values of <see cref="PlanSuggestion.Kind"/>: the only task changes a plan may propose.</summary>
public static class PlanSuggestionKinds
{
    /// <summary>The value is one of <c>Low</c>, <c>Medium</c>, <c>High</c>, <c>Urgent</c>.</summary>
    public const string SetPriority = "setPriority";

    /// <summary>The value is <c>yyyy-MM-dd</c>, today or later.</summary>
    public const string SetDueDate = "setDueDate";

    /// <summary>The value is <c>InProgress</c> (the only status a plan may set).</summary>
    public const string SetStatus = "setStatus";

    /// <summary>Every allowed kind, in the order the prompt lists them.</summary>
    public static IReadOnlyList<string> All { get; } = [SetPriority, SetDueDate, SetStatus];

    public static bool IsKnown(string? kind) =>
        kind is SetPriority or SetDueDate or SetStatus;
}
