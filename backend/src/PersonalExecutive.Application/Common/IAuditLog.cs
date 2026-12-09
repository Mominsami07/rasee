namespace PersonalExecutive.Application.Common;

/// <summary>
/// One audit trail entry: who did what to which target and how it ended. Actor is
/// <c>assistant</c> for a tool that ran on its own and <c>user-approval</c> for a tool the user
/// approved; <see cref="Details"/> is optional JSON (never secrets or model text).
/// </summary>
public sealed record AuditEntry(string Actor, string Action, string? Target, string Outcome, string? Details = null);

/// <summary>
/// The audit trail port. Infrastructure writes it to the existing <c>audit_log_entries</c> table.
/// Every executed write (a task created, updated, re-statused or deleted by a tool) is recorded.
/// </summary>
public interface IAuditLog
{
    Task RecordAsync(AuditEntry entry, CancellationToken cancellationToken);
}
