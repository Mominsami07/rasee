using System.Globalization;
using PersonalExecutive.Domain.Tasks;
using TaskStatus = PersonalExecutive.Domain.Tasks.TaskStatus;

namespace PersonalExecutive.Application.Tasks;

/// <summary>
/// Hand-written validators for the Tasks module (no validation library). Every validator checks
/// all rules, collects every field error and throws a single
/// <see cref="Common.ValidationException"/> at the end.
/// </summary>
public static class TaskValidators
{
    public const int TitleMaxLength = 200;
    public const int DescriptionMaxLength = 4000;

    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>
    /// Validates the shared fields of create and update. <paramref name="bindingErrors"/> (JSON
    /// type errors found while reading the body) are merged in, and a field that already has one
    /// is not validated again, so the response never reports the same field twice.
    /// </summary>
    public static ValidatedTaskInput ValidateTaskInput(
        string? title,
        string? description,
        string? status,
        string? priority,
        string? dueDate,
        Guid? categoryId,
        bool categoryExists = true,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null)
    {
        var errors = new ValidationErrorCollector(bindingErrors);

        var trimmedTitle = title?.Trim();
        if (!errors.HasErrorFor(FieldNames.Title))
        {
            if (string.IsNullOrEmpty(trimmedTitle))
            {
                errors.Add(FieldNames.Title, "Title is required.");
            }
            else if (trimmedTitle.Length > TitleMaxLength)
            {
                errors.Add(FieldNames.Title, $"Title must be at most {TitleMaxLength} characters.");
            }
        }

        var trimmedDescription = description?.Trim();
        if (!errors.HasErrorFor(FieldNames.Description) && trimmedDescription?.Length > DescriptionMaxLength)
        {
            errors.Add(FieldNames.Description, $"Description must be at most {DescriptionMaxLength} characters.");
        }

        var parsedStatus = TaskStatus.Todo;
        if (!errors.HasErrorFor(FieldNames.Status)
            && !string.IsNullOrWhiteSpace(status)
            && !EnumText.TryParse<TaskStatus>(status, out parsedStatus))
        {
            errors.Add(FieldNames.Status, $"Unknown task status '{status}'. {EnumText.AllowedValuesMessage<TaskStatus>()}");
        }

        var parsedPriority = TaskPriority.Medium;
        if (!errors.HasErrorFor(FieldNames.Priority)
            && !string.IsNullOrWhiteSpace(priority)
            && !EnumText.TryParse<TaskPriority>(priority, out parsedPriority))
        {
            errors.Add(FieldNames.Priority, $"Unknown task priority '{priority}'. {EnumText.AllowedValuesMessage<TaskPriority>()}");
        }

        if (!errors.HasErrorFor(FieldNames.CategoryId) && categoryId is not null && !categoryExists)
        {
            errors.Add(FieldNames.CategoryId, "Category does not exist.");
        }

        DateOnly? parsedDueDate = null;
        if (!errors.HasErrorFor(FieldNames.DueDate) && !string.IsNullOrWhiteSpace(dueDate))
        {
            if (DateOnly.TryParseExact(dueDate.Trim(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            {
                parsedDueDate = parsed;
            }
            else
            {
                errors.Add(FieldNames.DueDate, $"Due date must be a valid date in the format {DateFormat} (for example 2026-12-08).");
            }
        }

        errors.ThrowIfAny();

        return new ValidatedTaskInput(
            trimmedTitle!,
            string.IsNullOrEmpty(trimmedDescription) ? null : trimmedDescription,
            parsedStatus,
            parsedPriority,
            parsedDueDate,
            categoryId);
    }

    /// <summary>Validates the body of <c>PATCH /api/tasks/{id}/status</c>.</summary>
    public static TaskStatus ValidateStatusChange(
        string? status,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null)
    {
        var errors = new ValidationErrorCollector(bindingErrors);

        if (!errors.HasErrorFor(FieldNames.Status))
        {
            if (string.IsNullOrWhiteSpace(status))
            {
                errors.Add(FieldNames.Status, "Status is required.");
            }
            else if (!EnumText.TryParse<TaskStatus>(status, out _))
            {
                errors.Add(FieldNames.Status, $"Unknown task status '{status}'. {EnumText.AllowedValuesMessage<TaskStatus>()}");
            }
        }

        errors.ThrowIfAny();

        EnumText.TryParse<TaskStatus>(status, out var result);
        return result;
    }

    /// <summary>
    /// Validates a category create/update body, merging JSON binding errors the same way as
    /// <see cref="ValidateTaskInput"/>.
    /// </summary>
    public static ValidatedCategoryInput ValidateCategoryInput(
        string? name,
        string? color,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null)
    {
        var errors = new ValidationErrorCollector(bindingErrors);

        var trimmedName = name?.Trim();
        if (!errors.HasErrorFor(FieldNames.Name))
        {
            if (string.IsNullOrEmpty(trimmedName))
            {
                errors.Add(FieldNames.Name, "Name is required.");
            }
            else if (trimmedName.Length > CategoryValidators.NameMaxLength)
            {
                errors.Add(FieldNames.Name, $"Name must be at most {CategoryValidators.NameMaxLength} characters.");
            }
        }

        var trimmedColor = string.IsNullOrWhiteSpace(color) ? null : color.Trim();
        if (!errors.HasErrorFor(FieldNames.Color) && trimmedColor is not null && !CategoryValidators.IsValidColor(trimmedColor))
        {
            errors.Add(FieldNames.Color, "Color must be a hex color like #1A2B3C.");
        }

        errors.ThrowIfAny();

        return new ValidatedCategoryInput(trimmedName!, trimmedColor);
    }
}

/// <summary>Category-specific validation helpers.</summary>
public static class CategoryValidators
{
    public const int NameMaxLength = 50;

    /// <summary><c>#RRGGBB</c>, case-insensitive hex digits.</summary>
    public static bool IsValidColor(string color) =>
        color.Length == 7
        && color[0] == '#'
        && color.Skip(1).All(character => Uri.IsHexDigit(character));
}

/// <summary>Create/update task input after validation.</summary>
public sealed record ValidatedTaskInput(
    string Title,
    string? Description,
    TaskStatus Status,
    TaskPriority Priority,
    DateOnly? DueDate,
    Guid? CategoryId);

/// <summary>Category create/update input after validation.</summary>
public sealed record ValidatedCategoryInput(string Name, string? Color);
