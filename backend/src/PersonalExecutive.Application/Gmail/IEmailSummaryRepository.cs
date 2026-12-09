namespace PersonalExecutive.Application.Gmail;

/// <summary>Persistence port for the stored email AI summaries (EF Core in Infrastructure).</summary>
public interface IEmailSummaryRepository
{
    Task AddAsync(Domain.Gmail.EmailSummary summary, CancellationToken cancellationToken);

    /// <summary>The latest summary of one Gmail id and kind, or null.</summary>
    Task<Domain.Gmail.EmailSummary?> GetLatestAsync(string gmailId, string kind, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
