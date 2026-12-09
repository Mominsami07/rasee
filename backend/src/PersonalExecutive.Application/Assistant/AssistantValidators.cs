using PersonalExecutive.Application.Common;

namespace PersonalExecutive.Application.Assistant;

/// <summary>
/// Hand-written validators for the assistant API (no validation library). Each one checks every
/// rule, collects every field error and throws one <see cref="ValidationException"/> at the end, so
/// a single response reports all problems (a project rule). JSON type errors found while reading the
/// body are merged in through <c>bindingErrors</c> and a field is never reported twice.
/// </summary>
public static class AssistantValidators
{
    public const int MessageMaxLength = 8000;
    public const int TitleMaxLength = 60;

    /// <summary>Body of <c>POST /api/assistant/conversations/{id}/messages</c>.</summary>
    public static string ValidateMessageContent(
        string? content,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null)
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        Merge(errors, bindingErrors);

        var trimmed = content?.Trim();
        if (!errors.ContainsKey(FieldNames.Content))
        {
            if (string.IsNullOrEmpty(trimmed))
            {
                Add(errors, FieldNames.Content, "Message content is required.");
            }
            else if (trimmed.Length > MessageMaxLength)
            {
                Add(errors, FieldNames.Content, $"Message content must be at most {MessageMaxLength} characters.");
            }
        }

        ThrowIfAny(errors);
        return trimmed!;
    }

    /// <summary>Optional title of <c>POST /api/assistant/conversations</c>; null means "use the first message".</summary>
    public static string? ValidateConversationTitle(
        string? title,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null)
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        Merge(errors, bindingErrors);

        var trimmed = title?.Trim();
        if (!errors.ContainsKey(FieldNames.Title) && trimmed?.Length > TitleMaxLength)
        {
            Add(errors, FieldNames.Title, $"Title must be at most {TitleMaxLength} characters.");
        }

        ThrowIfAny(errors);
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    private static void Merge(Dictionary<string, List<string>> errors, IReadOnlyDictionary<string, string[]>? bindingErrors)
    {
        if (bindingErrors is null)
        {
            return;
        }

        foreach (var (field, messages) in bindingErrors)
        {
            errors[field] = [.. messages];
        }
    }

    private static void Add(Dictionary<string, List<string>> errors, string field, string message)
    {
        if (!errors.TryGetValue(field, out var messages))
        {
            messages = [];
            errors[field] = messages;
        }

        messages.Add(message);
    }

    private static void ThrowIfAny(Dictionary<string, List<string>> errors)
    {
        if (errors.Count == 0)
        {
            return;
        }

        throw new ValidationException(
            errors.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray(), StringComparer.Ordinal));
    }
}

/// <summary>Field names of the assistant API errors (camelCase, like the JSON).</summary>
internal static class FieldNames
{
    public const string Content = "content";
    public const string Title = "title";
}
