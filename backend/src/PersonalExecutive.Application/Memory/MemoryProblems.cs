using PersonalExecutive.Application.Common;

namespace PersonalExecutive.Application.Memory;

/// <summary>
/// The two rule failures of a memory write, as <see cref="ValidationException"/>s with a stable code
/// message: the 100-item cap and a duplicate text. The API maps them to 409 problem details (with
/// the code as <c>type</c>), and the <c>remember</c> tool reports them as a failed action, so the
/// same failure never looks different in the two paths.
/// </summary>
public static class MemoryProblems
{
    /// <summary>The cap is reached: nothing was created.</summary>
    public static ValidationException Limit() =>
        new(
            new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                [MemoryFieldNames.Text] = [$"{MemoryProblemCodes.Limit}: at most {Domain.Memory.MemoryItem.MaxItems} memory items can be saved. Delete one first."],
            },
            "The memory limit is reached.");

    /// <summary>An item with the same text (case-insensitive, trimmed) exists.</summary>
    public static ValidationException Duplicate() =>
        new(
            new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                [MemoryFieldNames.Text] = [$"{MemoryProblemCodes.Duplicate}: this note is already saved."],
            },
            "The memory item already exists.");
}
