using System.Globalization;
using System.Text.Json;
using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Domain.Dashboard;
using PersonalExecutive.Domain.Tasks;
using TaskStatus = PersonalExecutive.Domain.Tasks.TaskStatus;

namespace PersonalExecutive.Application.Dashboard;

/// <summary>The limits of one daily plan answer (D-014).</summary>
public static class DailyPlanLimits
{
    public const int MaxBlocks = 10;

    public const int MaxSuggestions = 10;

    public const int MaxAssumptions = 10;

    /// <summary>At most 40 open tasks are sent, with references T1..T40.</summary>
    public const int MaxTaskRefs = 40;

    public const int SummaryMaxLength = 1000;

    /// <summary>The maximum length of a block reason, a suggestion reason or an assumption.</summary>
    public const string TextMaxLengthDescription = "300";

    public const int ReasonMaxLength = 300;

    public const string TimeFormat = "HH:mm";
}

/// <summary>
/// The model answered with something the app cannot read (empty text, invalid JSON, the wrong root
/// shape, a missing summary). Nothing is stored: the API maps it to a 502 problem whose title is
/// <see cref="SafeMessage"/>. Item-level problems never throw: they drop the item and count it.
/// </summary>
public sealed class DailyPlanAnswerException : Exception
{
    public const string SafeMessage = "The AI answer could not be read";

    public DailyPlanAnswerException()
        : base(SafeMessage)
    {
    }
}

/// <summary>
/// Parses the model's daily plan answer <b>strictly</b> (D-014). The prompt asks for JSON only and
/// the answer is read with the same approach as the action-item parser: a markdown code fence or a
/// sentence around the object is removed (the span from the first <c>{</c> to the last <c>}</c>), then
/// the JSON is parsed and validated.
/// <para>
/// <b>Root problems are fatal</b> (<see cref="DailyPlanAnswerException"/>): unreadable JSON, a
/// non-object root, a missing or empty summary, a summary over 1000 characters, or a list property
/// that is not an array.
/// </para>
/// <para>
/// <b>Item problems drop the item and count it</b> (<see cref="ParsedDailyPlan.DroppedCount"/>): an
/// unknown task reference, a bad kind or value, block times that are not <c>HH:mm</c>, an end not
/// after the start, a block outside one free slot, blocks overlapping each other, and the items
/// beyond the limit (10 blocks, 10 suggestions, 10 assumptions). A reason or assumption longer
/// than 300 characters is dropped too.
/// </para>
/// <para>
/// <b>Refs become titles (B-006):</b> after the parse, every whole-word ref of this request that
/// appears in the summary, a block or suggestion reason, or an assumption is replaced by the task
/// title in double quotes (<see cref="DailyPlanTaskRefs.NameTasksInProse"/>). The length limits
/// are then applied again: a text that only became too long through the replacement is cut to the
/// limit, not dropped.
/// </para>
/// </summary>
public static class DailyPlanParser
{
    public static ParsedDailyPlan Parse(string? modelOutput, DailyPlanInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (string.IsNullOrWhiteSpace(modelOutput))
        {
            throw new DailyPlanAnswerException();
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(ExtractObject(modelOutput));
        }
        catch (JsonException)
        {
            throw new DailyPlanAnswerException();
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new DailyPlanAnswerException();
            }

            var summary = ReadString(root, "summary")?.Trim();
            if (string.IsNullOrEmpty(summary) || summary.Length > DailyPlanLimits.SummaryMaxLength)
            {
                throw new DailyPlanAnswerException();
            }

            var blocksElement = ReadArray(root, "blocks");
            var suggestionsElement = ReadArray(root, "suggestions");
            var assumptionsElement = ReadArray(root, "assumptions");

            var dropped = 0;
            var blocks = ParseBlocks(blocksElement, input, ref dropped);
            var suggestions = ParseSuggestions(suggestionsElement, input, ref dropped);
            var assumptions = ParseAssumptions(assumptionsElement, ref dropped);

            return WithTaskTitles(new ParsedDailyPlan(summary, blocks, suggestions, assumptions, dropped), input.Tasks);
        }
    }

    /// <summary>
    /// The prose of a parsed plan with its refs named as task titles (B-006), then the length limits
    /// applied again: a text that became too long only through the replacement is cut, never
    /// dropped (its item was already accepted or dropped by the parse).
    /// </summary>
    private static ParsedDailyPlan WithTaskTitles(ParsedDailyPlan parsed, IReadOnlyList<DailyPlanTaskRef> tasks) =>
        new(
            DailyPlanTaskRefs.NameTasksInProseWithin(parsed.Summary, tasks, DailyPlanLimits.SummaryMaxLength),
            parsed.Blocks
                .Select(block => block with { Reason = DailyPlanTaskRefs.NameTasksInProseWithin(block.Reason, tasks, DailyPlanLimits.ReasonMaxLength) })
                .ToArray(),
            parsed.Suggestions
                .Select(suggestion => suggestion with { Reason = DailyPlanTaskRefs.NameTasksInProseWithin(suggestion.Reason, tasks, DailyPlanLimits.ReasonMaxLength) })
                .ToArray(),
            parsed.Assumptions
                .Select(assumption => DailyPlanTaskRefs.NameTasksInProseWithin(assumption, tasks, DailyPlanLimits.ReasonMaxLength))
                .ToArray(),
            parsed.DroppedCount);

    private static List<ParsedPlanBlock> ParseBlocks(JsonElement items, DailyPlanInput input, ref int dropped)
    {
        var kept = new List<ParsedPlanBlock>();
        foreach (var item in items.EnumerateArray())
        {
            if (kept.Count >= DailyPlanLimits.MaxBlocks
                || !TryParseBlock(item, input, out var block)
                || Overlaps(kept, block!))
            {
                dropped++;
                continue;
            }

            kept.Add(block!);
        }

        return kept;
    }

    private static bool TryParseBlock(JsonElement item, DailyPlanInput input, out ParsedPlanBlock? block)
    {
        block = null;
        if (item.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var task = input.FindTask(ReadString(item, "taskRef"));
        var reason = ReadString(item, "reason")?.Trim();
        if (task is null
            || reason is null
            || reason.Length > DailyPlanLimits.ReasonMaxLength
            || !TryParseTime(ReadString(item, "start"), out var start)
            || !TryParseTime(ReadString(item, "end"), out var end)
            || end <= start
            || !IsInsideOneFreeSlot(input, start, end))
        {
            return false;
        }

        block = new ParsedPlanBlock(task.Number, start, end, reason);
        return true;
    }

    private static List<ParsedPlanSuggestion> ParseSuggestions(JsonElement items, DailyPlanInput input, ref int dropped)
    {
        var kept = new List<ParsedPlanSuggestion>();
        foreach (var item in items.EnumerateArray())
        {
            if (kept.Count >= DailyPlanLimits.MaxSuggestions
                || !TryParseSuggestion(item, input, out var suggestion))
            {
                dropped++;
                continue;
            }

            kept.Add(suggestion!);
        }

        return kept;
    }

    private static bool TryParseSuggestion(JsonElement item, DailyPlanInput input, out ParsedPlanSuggestion? suggestion)
    {
        suggestion = null;
        if (item.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var kind = ReadString(item, "kind")?.Trim();
        var task = input.FindTask(ReadString(item, "taskRef"));
        var value = ReadString(item, "value")?.Trim();
        var reason = ReadString(item, "reason")?.Trim();

        if (!PlanSuggestionKinds.IsKnown(kind)
            || task is null
            || reason is null
            || reason.Length > DailyPlanLimits.ReasonMaxLength
            || !IsValidValue(kind!, value, input.Date))
        {
            return false;
        }

        suggestion = new ParsedPlanSuggestion(kind!, task.Number, value!, reason);
        return true;
    }

    private static List<string> ParseAssumptions(JsonElement items, ref int dropped)
    {
        var kept = new List<string>();
        foreach (var item in items.EnumerateArray())
        {
            var text = item.ValueKind == JsonValueKind.String ? item.GetString()?.Trim() : null;
            if (kept.Count >= DailyPlanLimits.MaxAssumptions
                || string.IsNullOrEmpty(text)
                || text.Length > DailyPlanLimits.ReasonMaxLength)
            {
                dropped++;
                continue;
            }

            kept.Add(text);
        }

        return kept;
    }

    /// <summary>
    /// The value of one suggestion, checked exactly as the apply path would need it: a priority
    /// name, a due date today or later, or the only allowed status.
    /// </summary>
    public static bool IsValidValue(string kind, string? value, DateOnly today)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        return kind switch
        {
            PlanSuggestionKinds.SetPriority => Enum.GetNames<TaskPriority>().Contains(trimmed, StringComparer.Ordinal),
            PlanSuggestionKinds.SetDueDate =>
                DateOnly.TryParseExact(trimmed, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                && date >= today,
            PlanSuggestionKinds.SetStatus => string.Equals(trimmed, nameof(TaskStatus.InProgress), StringComparison.Ordinal),
            _ => false,
        };
    }

    /// <summary>A strict <c>HH:mm</c> time (the only format the prompt accepts).</summary>
    public static bool TryParseTime(string? value, out TimeOnly time)
    {
        time = default;
        return !string.IsNullOrWhiteSpace(value)
            && TimeOnly.TryParseExact(value.Trim(), DailyPlanLimits.TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
    }

    /// <summary>True when <c>[start, end)</c> lies inside one of the day's free slots.</summary>
    private static bool IsInsideOneFreeSlot(DailyPlanInput input, TimeOnly start, TimeOnly end)
    {
        var startInstant = DashboardFreeSlots.At(input.Date, start, input.TimeZone);
        var endInstant = DashboardFreeSlots.At(input.Date, end, input.TimeZone);

        return input.FreeSlots.Any(slot => startInstant >= slot.Start && endInstant <= slot.End);
    }

    /// <summary>True when the block shares time with one already kept.</summary>
    private static bool Overlaps(IEnumerable<ParsedPlanBlock> kept, ParsedPlanBlock candidate) =>
        kept.Any(block => block.Start < candidate.End && candidate.Start < block.End);

    /// <summary>A string property, or null when absent/null/another type (an item error, never a crash).</summary>
    private static string? ReadString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>An array property (missing = empty); any other type is a root error.</summary>
    private static JsonElement ReadArray(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return JsonDocument.Parse("[]").RootElement.Clone();
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            throw new DailyPlanAnswerException();
        }

        return value.Clone();
    }

    /// <summary>
    /// Some models wrap JSON in a markdown code fence or add a sentence around it; only that
    /// wrapping is removed (the span from the first <c>{</c> to the last <c>}</c>), and the JSON is
    /// still parsed and validated strictly.
    /// </summary>
    public static string ExtractObject(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var trimmed = text.Trim();
        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            var firstNewline = trimmed.IndexOf('\n');
            if (firstNewline >= 0)
            {
                var withoutOpening = trimmed[(firstNewline + 1)..];
                var closing = withoutOpening.LastIndexOf("```", StringComparison.Ordinal);
                trimmed = (closing >= 0 ? withoutOpening[..closing] : withoutOpening).Trim();
            }
        }

        if (trimmed.StartsWith('{'))
        {
            return trimmed;
        }

        var start = trimmed.IndexOf('{');
        var end = trimmed.LastIndexOf('}');
        return start >= 0 && end > start ? trimmed[start..(end + 1)] : trimmed;
    }
}
