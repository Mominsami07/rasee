using PersonalExecutive.Domain.Calendar;

namespace PersonalExecutive.Application.Calendar;

/// <summary>
/// Persistence port for <see cref="CalendarEventProposal"/> rows (EF Core in Infrastructure).
/// <para>
/// <see cref="TryTransitionAsync"/> is the single-use gate of an approval: it changes a proposal
/// only if its current status is the expected one, in one atomic statement, so a second approve
/// (or an approve after a reject, even from two parallel requests) changes nothing and Google is
/// called at most once per proposal.
/// </para>
/// </summary>
public interface ICalendarProposalRepository
{
    Task AddAsync(CalendarEventProposal proposal, CancellationToken cancellationToken);

    Task<CalendarEventProposal?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The proposals, newest first, optionally only one status.</summary>
    Task<IReadOnlyList<CalendarEventProposal>> ListAsync(CalendarProposalStatus? status, CancellationToken cancellationToken);

    /// <summary>The proposal made from a source reference (a plan block), or null (D-016).</summary>
    Task<CalendarEventProposal?> GetBySourceRefAsync(string sourceRef, CancellationToken cancellationToken);

    /// <summary>
    /// The proposals whose source reference is one of <paramref name="sourceRefs"/>, in one query
    /// (the plan responses link all of their blocks at once, D-016).
    /// </summary>
    Task<IReadOnlyList<CalendarEventProposal>> ListBySourceRefsAsync(
        IReadOnlyCollection<string> sourceRefs,
        CancellationToken cancellationToken);

    /// <summary>
    /// Atomically moves one proposal from <paramref name="expected"/> to <paramref name="next"/> and
    /// stamps <paramref name="now"/>; returns false when it was no longer in
    /// <paramref name="expected"/> (already approved, rejected or not found).
    /// </summary>
    Task<bool> TryTransitionAsync(
        Guid id,
        CalendarProposalStatus expected,
        CalendarProposalStatus next,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Stores the outcome of a claimed proposal: the Google event id and link (created) or an error
    /// code (failed), plus its final status.
    /// </summary>
    Task SetOutcomeAsync(
        Guid id,
        CalendarProposalStatus status,
        string? googleEventId,
        string? htmlLink,
        string? errorCode,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
