using System.Globalization;
using PersonalExecutive.Domain.Tasks;
using TaskStatus = PersonalExecutive.Domain.Tasks.TaskStatus;

namespace PersonalExecutive.Application.Tasks;

/// <summary>
/// Parses and validates the raw task list query string. All query errors are reported together
/// in one <see cref="Common.ValidationException"/>; invalid values are also removed from the
/// resulting query so a caller that catches the exception never sees garbage.
/// </summary>
public static class TaskQueryValidator
{
    public const int DefaultPageSize = TaskQuery.DefaultPageSize;
    public const int MaxPageSize = 100;
    public const int SearchMaxLength = 200;

    private const string DateFormat = "yyyy-MM-dd";

    public static TaskQuery Validate(TaskQueryRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var errors = new ValidationErrorCollector();

        var statuses = ParseEnumList<TaskStatus>(request.Status, FieldNames.Status, errors);
        var priorities = ParseEnumList<TaskPriority>(request.Priority, FieldNames.Priority, errors);

        Guid? categoryId = null;
        if (!string.IsNullOrWhiteSpace(request.CategoryId))
        {
            if (Guid.TryParse(request.CategoryId.Trim(), out var parsedCategoryId))
            {
                categoryId = parsedCategoryId;
            }
            else
            {
                errors.Add(FieldNames.CategoryId, "Category id must be a valid GUID.");
            }
        }

        var dueFrom = ParseDate(request.DueFrom, FieldNames.DueFrom, errors);
        var dueTo = ParseDate(request.DueTo, FieldNames.DueTo, errors);
        if (dueFrom is not null && dueTo is not null && dueFrom > dueTo)
        {
            errors.Add(FieldNames.DueFrom, "Due from must be on or before due to.");
        }

        bool? overdue = null;
        if (!string.IsNullOrWhiteSpace(request.Overdue))
        {
            if (bool.TryParse(request.Overdue.Trim(), out var parsedOverdue))
            {
                overdue = parsedOverdue;
            }
            else
            {
                errors.Add(FieldNames.Overdue, "Overdue must be 'true' or 'false'.");
            }
        }

        string? search = null;
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            search = request.Search.Trim();
            if (search.Length > SearchMaxLength)
            {
                errors.Add(FieldNames.Search, $"Search must be at most {SearchMaxLength} characters.");
            }
        }

        var sortBy = TaskSortBy.DueDate;
        if (!string.IsNullOrWhiteSpace(request.SortBy) && !EnumText.TryParse<TaskSortBy>(request.SortBy, out sortBy))
        {
            errors.Add(FieldNames.SortBy, $"Unknown sort field '{request.SortBy}'. {EnumText.AllowedValuesMessage<TaskSortBy>()}");
            sortBy = TaskSortBy.DueDate;
        }

        var sortDir = SortDirection.Asc;
        if (!string.IsNullOrWhiteSpace(request.SortDir) && !EnumText.TryParse<SortDirection>(request.SortDir, out sortDir))
        {
            errors.Add(FieldNames.SortDir, $"Unknown sort direction '{request.SortDir}'. {EnumText.AllowedValuesMessage<SortDirection>()}");
            sortDir = SortDirection.Asc;
        }

        var page = ParsePositiveInt(request.Page, FieldNames.Page, minimum: 1, maximum: null, defaultValue: 1, errors);
        var pageSize = ParsePositiveInt(request.PageSize, FieldNames.PageSize, minimum: 1, maximum: MaxPageSize, defaultValue: DefaultPageSize, errors);

        errors.ThrowIfAny();

        return new TaskQuery
        {
            Statuses = statuses,
            Priorities = priorities,
            CategoryId = categoryId,
            DueFrom = dueFrom,
            DueTo = dueTo,
            Overdue = overdue,
            Search = search,
            SortBy = sortBy,
            SortDir = sortDir,
            Page = page,
            PageSize = pageSize,
        };
    }

    /// <summary>Comma-separated enum names, case-insensitive; each unknown entry is a field error.</summary>
    private static IReadOnlyList<TEnum> ParseEnumList<TEnum>(string? raw, string field, ValidationErrorCollector errors)
        where TEnum : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return [];
        }

        var parsed = new List<TEnum>();
        foreach (var part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (EnumText.TryParse<TEnum>(part, out var value))
            {
                if (!parsed.Contains(value))
                {
                    parsed.Add(value);
                }
            }
            else
            {
                errors.Add(field, $"Unknown value '{part}'. {EnumText.AllowedValuesMessage<TEnum>()}");
            }
        }

        return parsed;
    }

    private static DateOnly? ParseDate(string? raw, string field, ValidationErrorCollector errors)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        if (DateOnly.TryParseExact(raw.Trim(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return date;
        }

        errors.Add(field, $"Date must be a valid date in the format {DateFormat} (for example 2026-12-08).");
        return null;
    }

    private static int ParsePositiveInt(
        string? raw,
        string field,
        int minimum,
        int? maximum,
        int defaultValue,
        ValidationErrorCollector errors)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return defaultValue;
        }

        if (!int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
        {
            errors.Add(field, "Must be a whole number.");
            return defaultValue;
        }

        if (value < minimum || (maximum is not null && value > maximum))
        {
            errors.Add(
                field,
                maximum is null
                    ? $"Must be at least {minimum}."
                    : $"Must be between {minimum} and {maximum}.");
            return defaultValue;
        }

        return value;
    }
}
