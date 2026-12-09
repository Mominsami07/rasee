using System.Text.Json;
using PersonalExecutive.Domain.Assistant;

namespace PersonalExecutive.Application.Assistant;

/// <summary>
/// One function tool offered to the model and executed by us. The schema must obey the SubQ strict
/// rules (<c>docs/SUBQ_API.md</c>): every object has <c>additionalProperties: false</c>, every
/// property is listed in <c>required</c>, and an optional field is a nullable type that is still
/// required. <see cref="AssistantToolCatalog"/> checks this at startup.
/// <para>
/// <see cref="Risk"/> decides how a call runs: reads and writes immediately, approval tools only
/// after the user approves the stored arguments. <see cref="ExecuteAsync"/> receives the parsed
/// arguments and must never throw for bad model input (it returns a failed
/// <see cref="ToolResult"/> instead).
/// </para>
/// </summary>
public interface IAssistantTool : IAssistantToolDefinition
{
    Task<ToolResult> ExecuteAsync(ToolArguments arguments, CancellationToken cancellationToken);
}

/// <summary>
/// The metadata half of a tool: everything the model and the catalogue need, with no dependency
/// at all. Every concrete tool exposes one as a static property (<c>Definition</c>), so the
/// singleton <see cref="AssistantToolCatalog"/> is built from metadata only and never from an
/// instance that would capture a scoped <c>DbContext</c>.
/// </summary>
public interface IAssistantToolDefinition
{
    string Name { get; }

    string Description { get; }

    /// <summary>The JSON schema of the arguments object (strict-mode compliant).</summary>
    string ParametersJson { get; }

    ToolRisk Risk { get; }
}
