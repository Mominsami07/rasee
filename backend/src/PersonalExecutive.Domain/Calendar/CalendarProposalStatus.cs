namespace PersonalExecutive.Domain.Calendar;

/// <summary>
/// Lifecycle of one <see cref="CalendarEventProposal"/> (stored as a string). The same single-use
/// rule as an email draft (D-011, D-012):
/// <para>
/// <c>Proposed</c> → <c>Approving</c> (an atomic conditional update, claimed before the Google
/// call) → <c>Created</c> (Google answered 2xx, or the event was found by its id) or
/// <c>Failed</c> (Google did not confirm it). <c>Proposed</c> → <c>Rejected</c>. A claimed proposal
/// never changes twice, so a second approve creates nothing.
/// </para>
/// </summary>
public enum CalendarProposalStatus
{
    /// <summary>The user wrote it; nothing was sent to Google.</summary>
    Proposed,

    /// <summary>One approve request claimed it and is calling Google right now.</summary>
    Approving,

    /// <summary>Google confirmed the event (it has a Google event id). No invitations were sent.</summary>
    Created,

    /// <summary>The Google call failed: no event is known to exist (the error code says why).</summary>
    Failed,

    /// <summary>The user rejected it; nothing was created.</summary>
    Rejected,
}
