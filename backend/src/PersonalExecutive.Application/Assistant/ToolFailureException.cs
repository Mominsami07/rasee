namespace PersonalExecutive.Application.Assistant;

/// <summary>
/// Thrown by a tool when the call cannot run but the arguments are not the problem (for example the
/// task does not exist). It carries the ready-to-send failed <see cref="ToolResult"/>, so the
/// message the model sees stays clear instead of becoming a generic validation error.
/// </summary>
public sealed class ToolFailureException(ToolResult result) : Exception(result?.Message)
{
    public ToolResult Result { get; } = result ?? throw new ArgumentNullException(nameof(result));
}
