using PersonalExecutive.Domain.Gmail;

namespace PersonalExecutive.Application.Gmail;

/// <summary>
/// Persistence port for <see cref="EmailDraft"/> rows (EF Core in Infrastructure).
/// <para>
/// <see cref="TryTransitionAsync"/> is the single-use gate of an approval: it changes a draft only
/// if its current status is the expected one, in one atomic statement, so a second approve (or an
/// approve after a reject, even from two parallel requests) changes nothing and Gmail is called at
/// most once per draft.
/// </para>
/// </summary>
public interface IEmailDraftRepository
{
    Task AddAsync(EmailDraft draft, CancellationToken cancellationToken);

    Task<EmailDraft?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The drafts, newest first, optionally only one status.</summary>
    Task<IReadOnlyList<EmailDraft>> ListAsync(EmailDraftStatus? status, CancellationToken cancellationToken);

    /// <summary>
    /// Atomically moves one draft from <paramref name="expected"/> to <paramref name="next"/> and
    /// stamps <paramref name="now"/>; returns false when it was no longer in
    /// <paramref name="expected"/> (already approved, rejected or not found).
    /// </summary>
    Task<bool> TryTransitionAsync(
        Guid id,
        EmailDraftStatus expected,
        EmailDraftStatus next,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Stores the outcome of a claimed draft: the Gmail draft id (created) or an error code
    /// (failed), plus its final status.
    /// </summary>
    Task SetOutcomeAsync(
        Guid id,
        EmailDraftStatus status,
        string? gmailDraftId,
        string? errorCode,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
