namespace PersonalExecutive.Infrastructure.Persistence;

/// <summary>
/// Platform audit trail entry. Every external action (mail, calendar, ...) is written here
/// once it has gone through the explicit approval step.
/// </summary>
public sealed class AuditLogEntry
{
    public Guid Id { get; set; }

    public DateTimeOffset OccurredAtUtc { get; set; }

    public string Actor { get; set; } = string.Empty;

    public string Action { get; set; } = string.Empty;

    public string? Target { get; set; }

    public string Outcome { get; set; } = string.Empty;

    public string? Details { get; set; }
}
