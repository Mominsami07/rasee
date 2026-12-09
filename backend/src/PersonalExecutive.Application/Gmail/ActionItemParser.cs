using System.Text.Json;
using System.Text.RegularExpressions;

namespace PersonalExecutive.Application.Gmail;

/// <summary>
/// Parses the model's action-item answer. The prompt asks for JSON only
/// (<c>{"items":[{"title","dueDate"?,"notes"?}]}</c>), and the answer is read <b>strictly</b>: an
/// unreadable or invalid answer never becomes a guessed item, it is
/// <see cref="EmailAiAnswerException"/> (502). Limits: at most 10 items, title 1..200 characters,
/// an optional due date as <c>yyyy-MM-dd</c>, notes up to 2000 characters.
/// </summary>
public static partial class ActionItemParser
{
    public const int MaxItems = 10;

    public const int TitleMaxLength = 200;

    public const int NotesMaxLength = 2000;

    public static IReadOnlyList<ProposedActionItem> Parse(string? modelOutput)
    {
        if (string.IsNullOrWhiteSpace(modelOutput))
        {
            throw new EmailAiAnswerException();
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(StripCodeFence(modelOutput));
        }
        catch (JsonException)
        {
            throw new EmailAiAnswerException();
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("items", out var items)
                || items.ValueKind != JsonValueKind.Array)
            {
                throw new EmailAiAnswerException();
            }

            if (items.GetArrayLength() > MaxItems)
            {
                throw new EmailAiAnswerException();
            }

            var parsed = new List<ProposedActionItem>();
            foreach (var item in items.EnumerateArray())
            {
                parsed.Add(ParseItem(item));
            }

            return parsed;
        }
    }

    private static ProposedActionItem ParseItem(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            throw new EmailAiAnswerException();
        }

        var title = ReadString(item, "title")?.Trim();
        if (string.IsNullOrEmpty(title) || title.Length > TitleMaxLength)
        {
            throw new EmailAiAnswerException();
        }

        var dueDate = ReadString(item, "dueDate")?.Trim();
        if (!string.IsNullOrEmpty(dueDate) && !DueDatePattern().IsMatch(dueDate))
        {
            throw new EmailAiAnswerException();
        }

        var notes = ReadString(item, "notes")?.Trim();
        if (notes?.Length > NotesMaxLength)
        {
            throw new EmailAiAnswerException();
        }

        return new ProposedActionItem(title, string.IsNullOrEmpty(dueDate) ? null : dueDate, string.IsNullOrEmpty(notes) ? null : notes);
    }

    /// <summary>A string property, or null when absent/null. Any other JSON type is invalid.</summary>
    private static string? ReadString(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : throw new EmailAiAnswerException();
    }

    /// <summary>
    /// Some models wrap JSON in a markdown code fence or add a sentence around it; only that
    /// wrapping is removed (the span from the first <c>{</c> to the last <c>}</c>), and the JSON is
    /// still parsed and validated strictly.
    /// </summary>
    private static string StripCodeFence(string text)
    {
        var trimmed = text.Trim();
        if (!trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            return ExtractObject(trimmed);
        }

        var firstNewline = trimmed.IndexOf('\n');
        if (firstNewline < 0)
        {
            return trimmed;
        }

        var withoutOpening = trimmed[(firstNewline + 1)..];
        var closing = withoutOpening.LastIndexOf("```", StringComparison.Ordinal);
        return ExtractObject(closing >= 0 ? withoutOpening[..closing].Trim() : withoutOpening);
    }

    private static string ExtractObject(string text)
    {
        if (text.StartsWith('{'))
        {
            return text;
        }

        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        return start >= 0 && end > start ? text[start..(end + 1)] : text;
    }

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex DueDatePattern();
}
