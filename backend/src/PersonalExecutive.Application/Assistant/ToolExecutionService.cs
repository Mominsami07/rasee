using System.Text.Json;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Domain.Assistant;

namespace PersonalExecutive.Application.Assistant;

/// <summary>
/// Executes the tool calls of one provider response, in order, recording one
/// <see cref="AssistantAction"/> per call.
/// <para>
/// Read and write tools run now; approval tools are validated now but only stored with status
/// <see cref="AssistantActionStatus.PendingApproval"/> (nothing runs until the user approves).
/// A call always produces an action and a tool message: unknown tool names, arguments that are not
/// valid JSON, schema violations and validator errors become a <c>failed</c> result listing every
/// message. Nothing here throws for model input, and the text sent to the model (and stored) is
/// sanitized: validation messages or a fixed internal error, never exception text.
/// </para>
/// </summary>
public sealed class ToolExecutionService(
    ToolRegistry registry,
    IAssistantActionRepository actions,
    IAuditLog auditLog,
    IClock clock)
{
    private const int MaxArgumentsLength = 20_000;

    /// <summary>Runs every call of <paramref name="toolCalls"/> and returns the stored actions in call order.</summary>
    public async Task<IReadOnlyList<AssistantAction>> ExecuteAsync(
        Guid conversationId,
        Guid assistantMessageId,
        IReadOnlyList<AiToolCall> toolCalls,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(toolCalls);

        var results = new List<AssistantAction>(toolCalls.Count);
        foreach (var call in toolCalls)
        {
            results.Add(await ExecuteOneAsync(conversationId, assistantMessageId, call, cancellationToken));
        }

        return results;
    }

    /// <summary>Executes one call and stores its action (the action is always persisted).</summary>
    public async Task<AssistantAction> ExecuteOneAsync(
        Guid conversationId,
        Guid assistantMessageId,
        AiToolCall call,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(call);

        var now = clock.UtcNow;
        var action = new AssistantAction
        {
            Id = Guid.NewGuid(),
            ConversationId = conversationId,
            MessageId = assistantMessageId,
            ToolCallId = call.Id,
            ToolName = call.Name,
            Arguments = ToolJson.NormalizeArguments(call.ArgumentsJson),
            CreatedAtUtc = now,
        };

        var tool = registry.Find(call.Name);
        if (tool is null)
        {
            action.Risk = ToolRisk.Read;
            action.Status = AssistantActionStatus.Failed;
            var errors = new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                ["tool"] = [$"Unknown tool '{call.Name}'. Available tools: {string.Join(", ", registry.All.Select(item => item.Name))}."],
            };
            Finish(action, ToolResult.Failed("The tool does not exist.", errors));
            await actions.AddAsync(action, cancellationToken);
            await actions.SaveChangesAsync(cancellationToken);
            return action;
        }

        action.Risk = tool.Risk;

        var parsed = ParseArguments(call.ArgumentsJson);
        if (parsed.Error is not null)
        {
            action.Status = AssistantActionStatus.Failed;
            Finish(action, ToolResult.Failed("The arguments are not valid JSON.", new Dictionary<string, string[]>
            {
                ["arguments"] = [parsed.Error],
            }));
            await actions.AddAsync(action, cancellationToken);
            await actions.SaveChangesAsync(cancellationToken);
            return action;
        }

        using var document = parsed.Document!;
        var arguments = ToolArguments.From(document.RootElement);
        arguments.AddRange(ToolArgumentValidator.Validate(document.RootElement, tool.ParametersJson));

        if (tool.Risk == ToolRisk.RequiresApproval)
        {
            await PrepareForApprovalAsync(action, tool, arguments, cancellationToken);
            await actions.AddAsync(action, cancellationToken);
            await actions.SaveChangesAsync(cancellationToken);
            return action;
        }

        // A write tool passes the argument (type/schema) errors to its service as binding errors, and
        // the service merges them with its own semantic checks and throws before any write, so the
        // model gets EVERY error at once (project rule "validation completeness"). Read tools fail early.
        var result = arguments.HasErrors && tool.Risk != ToolRisk.Write
            ? ToolResult.Failed("The arguments are invalid.", arguments.ToDictionary())
            : await ExecuteSafelyAsync(tool, arguments, cancellationToken);

        action.Status = result.Outcome == ToolOutcome.Succeeded
            ? AssistantActionStatus.Executed
            : AssistantActionStatus.Failed;
        Finish(action, result);
        await actions.AddAsync(action, cancellationToken);
        await actions.SaveChangesAsync(cancellationToken);

        if (tool.Risk == ToolRisk.Write && result.Outcome == ToolOutcome.Succeeded)
        {
            await RecordAuditAsync("assistant", tool.Name, result, cancellationToken);
        }

        return action;
    }

    /// <summary>
    /// Runs a tool, turning anything it throws into a sanitized failed result: a validation error
    /// keeps its field messages, a <see cref="ToolFailureException"/> keeps its clear message, and
    /// any other exception becomes the fixed internal error (its text could hold SQL, a path or a
    /// connection string and never reaches the model or the stored result).
    /// </summary>
    private static async Task<ToolResult> ExecuteSafelyAsync(
        IAssistantTool tool,
        ToolArguments arguments,
        CancellationToken cancellationToken)
    {
        try
        {
            return await tool.ExecuteAsync(arguments, cancellationToken);
        }
        catch (ValidationException exception)
        {
            return ToolResult.Failed("The arguments are invalid.", exception.Errors);
        }
        catch (ToolFailureException exception)
        {
            return exception.Result;
        }
        catch (Exception)
        {
            return ToolResult.Failed(ToolJson.InternalErrorMessage);
        }
    }

    /// <summary>
    /// Validates an approval call and stores it as pending. Invalid arguments fail the action now
    /// (nothing is stored for approval); otherwise the normalized arguments of the tool's
    /// preparation are the ones the approval will execute.
    /// </summary>
    private async Task PrepareForApprovalAsync(
        AssistantAction action,
        IAssistantTool tool,
        ToolArguments arguments,
        CancellationToken cancellationToken)
    {
        if (tool is not IApprovalRequiredTool approvalTool)
        {
            action.Status = AssistantActionStatus.Failed;
            Finish(action, ToolResult.Failed(ToolJson.InternalErrorMessage));
            return;
        }

        var prepared = arguments.HasErrors
            ? ToolResult.Failed("The arguments are invalid.", arguments.ToDictionary())
            : await PrepareSafelyAsync(approvalTool, arguments, cancellationToken);

        if (prepared.Outcome == ToolOutcome.PendingApproval)
        {
            action.Status = AssistantActionStatus.PendingApproval;
            if (prepared.Data is { } data)
            {
                action.Arguments = data.GetRawText();
            }

            // The stored message describes the action for the approval card; the model always
            // gets the fixed "waiting for approval" line (ToolJson.BuildToolMessage).
            Finish(action, ToolResult.PendingApproval(prepared.Message));
        }
        else if (prepared.Outcome == ToolOutcome.Failed)
        {
            action.Status = AssistantActionStatus.Failed;
            Finish(action, prepared);
        }
        else
        {
            // An approval tool must never succeed while preparing: that would be an unreviewed write.
            action.Status = AssistantActionStatus.Failed;
            Finish(action, ToolResult.Failed(ToolJson.InternalErrorMessage));
        }
    }

    /// <summary>Prepares an approval call, with the same sanitization as <see cref="ExecuteSafelyAsync"/>.</summary>
    private static async Task<ToolResult> PrepareSafelyAsync(
        IApprovalRequiredTool tool,
        ToolArguments arguments,
        CancellationToken cancellationToken)
    {
        try
        {
            return await tool.PrepareAsync(arguments, cancellationToken);
        }
        catch (ValidationException exception)
        {
            return ToolResult.Failed("The arguments are invalid.", exception.Errors);
        }
        catch (ToolFailureException exception)
        {
            return exception.Result;
        }
        catch (Exception)
        {
            return ToolResult.Failed(ToolJson.InternalErrorMessage);
        }
    }

    /// <summary>Stores the sanitized result JSON and the errors of the action.</summary>
    private static void Finish(AssistantAction action, ToolResult result)
    {
        action.Result = ToolJson.SerializeResult(action.Id, result);
        action.Errors = ToolJson.SerializeErrors(result.Errors);
    }

    /// <summary>
    /// Writes the audit entry of a write that really ran. The actor is <c>assistant</c> for an
    /// automatic write and <c>user-approval</c> for an approved one.
    /// </summary>
    public async Task RecordAuditAsync(string actor, string toolName, ToolResult result, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(toolName);
        ArgumentNullException.ThrowIfNull(result);

        await auditLog.RecordAsync(
            new AuditEntry(
                actor,
                toolName,
                Target: ReadTargetId(result.Data),
                Outcome: result.Outcome == ToolOutcome.Succeeded ? "executed" : "failed"),
            cancellationToken);
    }

    /// <summary>The id of the affected entity, when the tool's data carries one.</summary>
    private static string? ReadTargetId(JsonElement? data) =>
        data is { ValueKind: JsonValueKind.Object } element
        && element.TryGetProperty("id", out var id)
        && id.ValueKind == JsonValueKind.String
            ? id.GetString()
            : null;

    private static (JsonDocument? Document, string? Error) ParseArguments(string? argumentsJson)
    {
        if (string.IsNullOrWhiteSpace(argumentsJson))
        {
            return (JsonDocument.Parse("{}"), null);
        }

        if (argumentsJson.Length > MaxArgumentsLength)
        {
            return (null, $"Arguments must be at most {MaxArgumentsLength} characters.");
        }

        try
        {
            return (JsonDocument.Parse(argumentsJson), null);
        }
        catch (JsonException)
        {
            // The parser's text is not sent: it quotes the raw model output.
            return (null, "Arguments must be a valid JSON object.");
        }
    }
}
