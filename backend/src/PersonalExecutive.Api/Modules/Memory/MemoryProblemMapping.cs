using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Memory;

namespace PersonalExecutive.Api.Modules.Memory;

/// <summary>
/// Maps the two rule failures of a memory write to 409 problem details with a stable code in
/// <c>type</c> (and in <c>code</c>): <c>memory_limit</c> when the 100-item cap is reached and
/// <c>memory_duplicate</c> when the text already exists (case-insensitive, trimmed). The field
/// errors the service collected (with the same codes in their messages) stay in <c>errors</c>.
/// </summary>
public static class MemoryProblemMapping
{
    /// <summary>The problem of a memory rule failure, or null when the exception is not one of them.</summary>
    public static IResult? ToProblem(ValidationException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        var code = CodeOf(exception);
        if (code is null)
        {
            return null;
        }

        return TypedResults.Problem(
            title: code == MemoryProblemCodes.Limit ? "The memory limit is reached." : "The memory item already exists.",
            detail: exception.Message,
            statusCode: StatusCodes.Status409Conflict,
            type: MemoryProblemCodes.TypeOf(code),
            extensions: new Dictionary<string, object?>
            {
                ["code"] = code,
                ["errors"] = exception.Errors,
            });
    }

    /// <summary>Runs an endpoint action and maps a memory rule failure (a plain validation error keeps propagating).</summary>
    public static async Task<IResult> WithMemoryErrors(Func<Task<IResult>> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        try
        {
            return await action();
        }
        catch (ValidationException exception) when (ToProblem(exception) is { } mapped)
        {
            return mapped;
        }
    }

    /// <summary>The rule code carried by a field error message (<c>memory_limit: ...</c>), or null.</summary>
    private static string? CodeOf(ValidationException exception)
    {
        var messages = exception.Errors.SelectMany(pair => pair.Value);
        foreach (var code in new[] { MemoryProblemCodes.Limit, MemoryProblemCodes.Duplicate })
        {
            if (messages.Any(message => message.StartsWith(code, StringComparison.Ordinal)))
            {
                return code;
            }
        }

        return null;
    }
}
