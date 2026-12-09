using PersonalExecutive.Application.Common;

namespace PersonalExecutive.Application.Tasks;

/// <summary>
/// Collects field errors while validating so that every problem is reported at once (project rule:
/// "return ProblemDetails with all field errors at once") before a single
/// <see cref="ValidationException"/> is thrown. It can be seeded with errors that were found
/// earlier (for example JSON binding errors from the request body), and a validator skips a field
/// that already has an error so the same field is never reported twice.
/// </summary>
internal sealed class ValidationErrorCollector
{
    private readonly Dictionary<string, List<string>> _errors = new(StringComparer.Ordinal);

    public ValidationErrorCollector(IReadOnlyDictionary<string, string[]>? existingErrors = null)
    {
        if (existingErrors is null)
        {
            return;
        }

        foreach (var (field, messages) in existingErrors)
        {
            _errors[field] = [.. messages];
        }
    }

    public bool HasErrors => _errors.Count > 0;

    /// <summary>True when the field was already reported (seeded or added earlier).</summary>
    public bool HasErrorFor(string field) => _errors.ContainsKey(field);

    public void Add(string field, string message)
    {
        if (!_errors.TryGetValue(field, out var messages))
        {
            messages = [];
            _errors[field] = messages;
        }

        messages.Add(message);
    }

    /// <summary>Throws when at least one error was collected; does nothing otherwise.</summary>
    public void ThrowIfAny()
    {
        if (!HasErrors)
        {
            return;
        }

        throw new ValidationException(
            _errors.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray(), StringComparer.Ordinal));
    }
}
