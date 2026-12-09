using System.Text.Json;

namespace PersonalExecutive.Application.Assistant;

/// <summary>
/// How a tool call ended, in the three states the model is told about (never more):
/// <see cref="Succeeded"/>, <see cref="PendingApproval"/> (validated and stored, not executed yet)
/// or <see cref="Failed"/>.
/// </summary>
public enum ToolOutcome
{
    Succeeded,
    PendingApproval,
    Failed,
}

/// <summary>
/// What a tool returns. <see cref="Data"/> is the tool's JSON payload (an object or array),
/// <see cref="Errors"/> carries field errors (the same shape as a validation problem details)
/// and <see cref="Message"/> is a short, human-readable line that is always safe to show.
/// </summary>
public sealed record ToolResult(
    ToolOutcome Outcome,
    JsonElement? Data,
    IReadOnlyDictionary<string, string[]>? Errors,
    string Message)
{
    public bool IsSucceeded => Outcome == ToolOutcome.Succeeded;

    public static ToolResult Success(JsonElement? data, string message) =>
        new(ToolOutcome.Succeeded, data, null, message);

    public static ToolResult PendingApproval(string message) =>
        new(ToolOutcome.PendingApproval, null, null, message);

    public static ToolResult Failed(string message, IReadOnlyDictionary<string, string[]>? errors = null) =>
        new(ToolOutcome.Failed, null, errors, message);
}
