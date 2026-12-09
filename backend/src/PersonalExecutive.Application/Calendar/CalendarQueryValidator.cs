using System.Globalization;
using PersonalExecutive.Application.Common;

namespace PersonalExecutive.Application.Calendar;

/// <summary>The field names of the Calendar errors (camelCase, like the JSON and the query string).</summary>
public static class CalendarFieldNames
{
    public const string Date = "date";

    public const string Start = "start";

    public const string Summary = "summary";

    public const string Description = "description";

    public const string Location = "location";

    public const string End = "end";

    public const string Status = "status";

    public const string Id = "id";
}

/// <summary>
/// Parses and validates the query strings of the Calendar read endpoints. Every invalid value is
/// collected and thrown together in one <see cref="ValidationException"/>, so one 400 reports them
/// all (never the first only).
/// </summary>
public static class CalendarQueryValidator
{
    public const string DateFormat = "yyyy-MM-dd";

    /// <summary><c>GET /api/calendar/day?date=</c>: empty means today, otherwise a strict date.</summary>
    public static DateOnly ParseDay(string? date, DateOnly today)
    {
        if (string.IsNullOrWhiteSpace(date))
        {
            return today;
        }

        return TryParseDate(date, CalendarFieldNames.Date, out var parsed) ? parsed : throw InvalidDateFormat(CalendarFieldNames.Date, date);
    }

    /// <summary>
    /// <c>GET /api/calendar/week?start=</c>: empty means the Monday of the week of
    /// <paramref name="today"/>; anything that is not a Monday is a field error.
    /// </summary>
    public static DateOnly ParseWeekStart(string? start, DateOnly today)
    {
        if (string.IsNullOrWhiteSpace(start))
        {
            return CalendarWindows.MondayOf(today);
        }

        if (!TryParseDate(start, CalendarFieldNames.Start, out var parsed))
        {
            throw InvalidDateFormat(CalendarFieldNames.Start, start);
        }

        if (parsed.DayOfWeek != DayOfWeek.Monday)
        {
            throw new ValidationException(new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                [CalendarFieldNames.Start] = ["A week must start on a Monday (for example 2026-03-23)."],
            });
        }

        return parsed;
    }

    /// <summary>
    /// Reads the optional <c>status</c> filter of <c>GET /api/calendar/proposals</c>: empty means
    /// every status; an unknown value is a field error listing the allowed ones.
    /// </summary>
    public static Domain.Calendar.CalendarProposalStatus? ParseStatus(string? status)
    {
        if (string.IsNullOrWhiteSpace(status))
        {
            return null;
        }

        var trimmed = status.Trim();
        if (!char.IsDigit(trimmed[0])
            && Enum.TryParse<Domain.Calendar.CalendarProposalStatus>(trimmed, ignoreCase: true, out var parsed)
            && Enum.IsDefined(parsed))
        {
            return parsed;
        }

        throw new ValidationException(new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            [CalendarFieldNames.Status] =
            [
                $"Unknown proposal status '{status}'. Allowed values: {string.Join(", ", Enum.GetNames<Domain.Calendar.CalendarProposalStatus>())}.",
            ],
        });
    }

    /// <summary>A strict <c>yyyy-MM-dd</c> date (no other format, no time part).</summary>
    public static bool TryParseDate(string? value, string field, out DateOnly parsed)
    {
        parsed = default;
        return !string.IsNullOrWhiteSpace(value)
               && DateOnly.TryParseExact(value.Trim(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed);
    }

    private static ValidationException InvalidDateFormat(string field, string? value) =>
        new(new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            [field] = [$"'{value}' is not a date. Use the format {DateFormat}."],
        });
}
