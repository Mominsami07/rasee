using PersonalExecutive.Application.Common;

namespace PersonalExecutive.Infrastructure.Persistence.Repositories;

/// <summary>
/// Writes the audit trail to the existing <c>audit_log_entries</c> table (the platform trail for
/// tool writes: a task created by the assistant or a task changed by an approved action).
/// </summary>
public sealed class AuditLog(AppDbContext dbContext) : IAuditLog
{
    public async Task RecordAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);

        dbContext.AuditLogEntries.Add(new AuditLogEntry
        {
            Id = Guid.NewGuid(),
            OccurredAtUtc = DateTimeOffset.UtcNow,
            Actor = entry.Actor,
            Action = entry.Action,
            Target = entry.Target,
            Outcome = entry.Outcome,
            Details = entry.Details,
        });

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
