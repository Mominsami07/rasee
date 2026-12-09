namespace PersonalExecutive.Domain.Assistant;

/// <summary>
/// Lifecycle of one <see cref="AssistantAction"/> (one tool call of the model). Stored as a string.
/// <para>
/// A read or write tool ends as <see cref="Executed"/> or <see cref="Failed"/>. An approval tool
/// starts as <see cref="PendingApproval"/> and the user decides: approve runs the stored arguments
/// once, ending as <see cref="ApprovedExecuted"/> or <see cref="ApprovalFailed"/> (for example the
/// task was deleted meanwhile); reject ends as <see cref="Rejected"/>. Both transitions are
/// single-use, so an action never changes twice.
/// </para>
/// </summary>
public enum AssistantActionStatus
{
    /// <summary>The tool ran and reported success (read, write).</summary>
    Executed,

    /// <summary>The tool did not run (invalid arguments) or reported a failure.</summary>
    Failed,

    /// <summary>The arguments are valid and stored; waiting for the user's approval.</summary>
    PendingApproval,

    /// <summary>The user approved and the tool ran successfully.</summary>
    ApprovedExecuted,

    /// <summary>The user approved but the tool failed (for example the task no longer exists).</summary>
    ApprovalFailed,

    /// <summary>The user rejected the action; nothing was executed.</summary>
    Rejected,
}
