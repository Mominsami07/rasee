using System.Text.RegularExpressions;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Domain.Memory;

namespace PersonalExecutive.Application.Memory;

/// <summary>
/// Hand-written validators of the Memory module (no validation library, D-015). Each one checks
/// every rule of its input, collects every field error and throws one
/// <see cref="ValidationException"/> at the end, so one response reports all problems. JSON type
/// errors found while reading the body are merged in, and a field that already has one is not
/// validated again.
/// </summary>
public static partial class MemoryValidators
{
    /// <summary>Text that looks like an <c>sk-</c> API key: the prefix and 20+ letters/digits.</summary>
    [GeneratedRegex("sk-[A-Za-z0-9]{20,}", RegexOptions.CultureInvariant)]
    private static partial Regex SecretApiKey();

    /// <summary>A run of 32 or more hex characters (a key, a token, a hash).</summary>
    [GeneratedRegex("[0-9A-Fa-f]{32,}", RegexOptions.CultureInvariant)]
    private static partial Regex SecretHexRun();

    /// <summary>Google OAuth client secret prefix.</summary>
    private const string GoogleClientSecretPrefix = "GOCSPX";

    /// <summary>
    /// Validates the text, category and pinned flag of a create or update body. All errors are
    /// reported together (for example an empty text and an unknown category).
    /// </summary>
    public static ValidatedMemoryInput ValidateInput(
        string? text,
        string? category,
        bool? pinned,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null)
    {
        var errors = new ValidationErrorCollector(bindingErrors);

        var trimmedText = text?.Trim();
        if (!errors.HasErrorFor(MemoryFieldNames.Text))
        {
            if (string.IsNullOrEmpty(trimmedText))
            {
                errors.Add(MemoryFieldNames.Text, "Text is required.");
            }
            else if (trimmedText.Length < MemoryItem.TextMinLength)
            {
                errors.Add(MemoryFieldNames.Text, $"Text must be at least {MemoryItem.TextMinLength} characters.");
            }
            else if (trimmedText.Length > MemoryItem.TextMaxLength)
            {
                errors.Add(MemoryFieldNames.Text, $"Text must be at most {MemoryItem.TextMaxLength} characters.");
            }
            else if (trimmedText.Contains('\r', StringComparison.Ordinal) || trimmedText.Contains('\n', StringComparison.Ordinal))
            {
                errors.Add(MemoryFieldNames.Text, "Text must be one line (no line breaks).");
            }
            else if (LooksLikeSecret(trimmedText))
            {
                errors.Add(
                    MemoryFieldNames.Text,
                    $"{MemoryProblemCodes.Secret}: text must not contain a password, API key or other secret.");
            }
        }

        var parsedCategory = MemoryCategory.Other;
        if (!errors.HasErrorFor(MemoryFieldNames.Category))
        {
            if (string.IsNullOrWhiteSpace(category))
            {
                errors.Add(MemoryFieldNames.Category, $"Category is required. {EnumText.AllowedValuesMessage<MemoryCategory>()}");
            }
            else if (!EnumText.TryParse<MemoryCategory>(category, out parsedCategory))
            {
                errors.Add(
                    MemoryFieldNames.Category,
                    $"Unknown memory category '{category}'. {EnumText.AllowedValuesMessage<MemoryCategory>()}");
            }
        }

        errors.ThrowIfAny();

        return new ValidatedMemoryInput(trimmedText!, parsedCategory, pinned ?? false);
    }

    /// <summary>
    /// Validates the optional <c>?category=</c> query of <c>GET /api/memory</c>: empty means every
    /// item, an unknown value is a field error. A repeated parameter is reported once.
    /// </summary>
    public static MemoryCategory? ValidateCategoryQuery(string? category)
    {
        if (string.IsNullOrWhiteSpace(category))
        {
            return null;
        }

        if (EnumText.TryParse<MemoryCategory>(category, out var parsed))
        {
            return parsed;
        }

        throw new ValidationException(new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            [MemoryFieldNames.Category] =
            [
                $"Unknown memory category '{category}'. {EnumText.AllowedValuesMessage<MemoryCategory>()}",
            ],
        });
    }

    /// <summary>
    /// True when the text looks like a credential: an <c>sk-</c> key, a Google client secret or a
    /// long hex run. The check is deliberately broad: a false positive only asks the user to
    /// rephrase a note, a false negative would send a secret to the model.
    /// </summary>
    public static bool LooksLikeSecret(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        return SecretApiKey().IsMatch(text)
            || text.Contains(GoogleClientSecretPrefix, StringComparison.Ordinal)
            || SecretHexRun().IsMatch(text);
    }
}

/// <summary>A create/update body after validation.</summary>
public sealed record ValidatedMemoryInput(string Text, MemoryCategory Category, bool Pinned);
