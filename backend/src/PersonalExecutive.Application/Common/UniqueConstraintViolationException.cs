namespace PersonalExecutive.Application.Common;

/// <summary>
/// Thrown when a unique database constraint rejects a write (for example a category name that
/// already exists). Infrastructure translates the provider exception into this one so the
/// application layer can turn it into a field error without referencing EF Core.
/// </summary>
public sealed class UniqueConstraintViolationException(string constraintName)
    : Exception($"A unique constraint was violated ({constraintName}).")
{
    public string ConstraintName { get; } = constraintName;
}
