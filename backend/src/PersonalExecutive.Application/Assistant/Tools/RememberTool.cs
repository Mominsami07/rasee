using PersonalExecutive.Application.Memory;
using PersonalExecutive.Domain.Assistant;
using PersonalExecutive.Domain.Memory;

namespace PersonalExecutive.Application.Assistant.Tools;

/// <summary>
/// <c>remember</c> (requires approval): saves one short note about the user (a preference, a
/// person, a routine or something else) so it is kept across conversations (D-015).
/// <para>
/// It is an approval tool on purpose: a task title in a tool result can carry email text, so an
/// injected "remember that..." must never become a lasting instruction without the user seeing it
/// in the approval card. <see cref="PrepareAsync"/> runs the same validators as the REST API plus
/// the duplicate and cap checks and stores the normalized arguments; <see cref="ExecuteAsync"/>
/// runs only after approval and re-checks everything, so a duplicate that appeared meanwhile is a
/// failed action, never a success.
/// </para>
/// </summary>
public sealed class RememberTool(IMemoryService memory) : IApprovalRequiredTool
{
    private readonly IMemoryService _memory = memory ?? throw new ArgumentNullException(nameof(memory));

    /// <summary>The metadata of the tool (no dependencies): what the singleton catalogue holds.</summary>
    public static AssistantToolDefinition Definition { get; } = new(
        "remember",
        "Saves a short note about the user to memory. Use it only when the user explicitly asks you to remember " +
        "something about themselves. It does NOT run immediately: the user must approve it in the app first. " +
        "text is 3-300 characters on one line, without secrets; category is one of preference, person, routine, other.",
        ToolSchema.Object()
            .RequiredString("category", $"What the note is about. {TaskToolHelpers.MemoryCategoryValues}")
            .RequiredString("text", "The note to keep, as the user stated it (3-300 characters, one line).")
            .ToJson(),
        ToolRisk.RequiresApproval);

    public string Name => Definition.Name;

    public string Description => Definition.Description;

    public ToolRisk Risk => Definition.Risk;

    public string ParametersJson => Definition.ParametersJson;

    /// <summary>Validates, checks duplicates and the cap, and stores the normalized arguments. Writes nothing.</summary>
    public async Task<ToolResult> PrepareAsync(ToolArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        if (arguments.HasErrors)
        {
            return ToolResult.Failed("The arguments are invalid.", arguments.ToDictionary());
        }

        var text = arguments.RequiredString("text");
        var category = arguments.RequiredString("category");
        if (arguments.HasErrors)
        {
            return ToolResult.Failed("The arguments are invalid.", arguments.ToDictionary());
        }

        ValidatedMemoryInput input;
        try
        {
            input = MemoryValidators.ValidateInput(text, category, pinned: null);
            await _memory.EnsureCanRememberAsync(input.Text, cancellationToken);
        }
        catch (Common.ValidationException exception)
        {
            arguments.AddRange(exception.Errors);
            return ToolResult.Failed("The arguments are invalid.", arguments.ToDictionary());
        }

        var stored = TaskToolHelpers.ToJson(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("category", MemoryPromptBlock.CategoryName(input.Category));
            writer.WriteString("text", input.Text);
            writer.WriteEndObject();
        });

        return ToolResult.PendingApproval($"Save to memory: \"{input.Text}\" ({MemoryPromptBlock.CategoryName(input.Category)})")
            with
            { Data = TaskToolHelpers.Element(stored) };
    }

    /// <summary>Runs with the stored (normalized) arguments after the user approved.</summary>
    public async Task<ToolResult> ExecuteAsync(ToolArguments arguments, CancellationToken cancellationToken) =>
        await TaskToolHelpers.RunAsync(arguments, async () =>
        {
            var input = MemoryValidators.ValidateInput(
                arguments.OptionalString("text"),
                arguments.OptionalString("category"),
                pinned: null,
                arguments.HasErrors ? arguments.ToDictionary() : null);

            // Re-checked after approval: the world may have changed while the card was waiting.
            await _memory.EnsureCanRememberAsync(input.Text, cancellationToken);

            var created = await _memory.CreateAsync(input, MemorySource.Assistant, cancellationToken);

            return ToolResult.Success(
                TaskToolHelpers.Element(TaskToolHelpers.ToJson(writer =>
                {
                    writer.WriteStartObject();
                    writer.WriteString("id", created.Id);
                    writer.WriteString("category", MemoryPromptBlock.CategoryName(created.Category));
                    writer.WriteEndObject();
                })),
                $"Saved to memory: \"{created.Text}\" ({MemoryPromptBlock.CategoryName(created.Category)})");
        });
}
