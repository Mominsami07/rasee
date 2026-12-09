namespace PersonalExecutive.Domain.Gmail;

/// <summary>
/// Lifecycle of one <see cref="EmailDraft"/> (stored as a string). The same single-use rule as an
/// assistant action approval (D-011):
/// <para>
/// <c>Proposed</c> → <c>Approving</c> (an atomic conditional update, claimed before the Gmail
/// call) → <c>Created</c> (Gmail answered 2xx) or <c>Failed</c> (Gmail did not confirm it).
/// <c>Proposed</c> → <c>Rejected</c>. A claimed draft never changes twice, so a second approve
/// creates nothing.
/// </para>
/// </summary>
public enum EmailDraftStatus
{
    /// <summary>The AI suggested it (or the user edited it); nothing was sent to Gmail.</summary>
    Proposed,

    /// <summary>One approve request claimed it and is calling Gmail right now.</summary>
    Approving,

    /// <summary>Gmail confirmed the draft (it has a Gmail draft id). It was not sent.</summary>
    Created,

    /// <summary>The Gmail call failed: no draft is known to exist.</summary>
    Failed,

    /// <summary>The user rejected it; nothing was created in Gmail.</summary>
    Rejected,
}
