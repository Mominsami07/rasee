using Microsoft.EntityFrameworkCore;
using PersonalExecutive.Application.Gmail;
using PersonalExecutive.Domain.Gmail;

namespace PersonalExecutive.Infrastructure.Persistence.Repositories;

/// <summary>EF Core implementation of <see cref="IEmailSummaryRepository"/> (latest first).</summary>
public sealed class EmailSummaryRepository(AppDbContext dbContext) : IEmailSummaryRepository
{
    public Task AddAsync(EmailSummary summary, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(summary);
        return dbContext.EmailSummaries.AddAsync(summary, cancellationToken).AsTask();
    }

    public Task<EmailSummary?> GetLatestAsync(string gmailId, string kind, CancellationToken cancellationToken) =>
        dbContext.EmailSummaries
            .AsNoTracking()
            .Where(summary => summary.GmailId == gmailId && summary.Kind == kind)
            .OrderByDescending(summary => summary.CreatedAtUtc)
            .ThenByDescending(summary => summary.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => dbContext.SaveChangesAsync(cancellationToken);
}
