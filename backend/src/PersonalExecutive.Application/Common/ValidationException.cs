namespace PersonalExecutive.Application.Common;

/// <summary>
/// Thrown when input validation fails. Carries every field error at once so the API can return
/// a single <c>ValidationProblemDetails</c> response.
/// </summary>
public sealed class ValidationException : Exception
{
    public ValidationException(IReadOnlyDictionary<string, string[]> errors)
        : this(errors, "One or more validation errors occurred.")
    {
    }

    public ValidationException(IReadOnlyDictionary<string, string[]> errors, string message)
        : base(message)
    {
        ArgumentNullException.ThrowIfNull(errors);
        Errors = errors;
    }

    public IReadOnlyDictionary<string, string[]> Errors { get; }
}
