using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Common;

namespace PersonalExecutive.Application.Dashboard;

/// <summary>The field names of the Dashboard errors (camelCase, like the query string).</summary>
public static class DashboardFieldNames
{
    public const string Date = "date";
}

/// <summary>
/// Parses and validates the query strings of the Dashboard read endpoints (D-014). The date is
/// optional (empty = today in the planning zone) and otherwise a strict <c>yyyy-MM-dd</c>. Every
/// invalid value is collected and thrown together in one <see cref="ValidationException"/>, so one
/// 400 reports them all (never the first only).
/// </summary>
public static class DashboardQueryValidator
{
    /// <summary><c>GET /api/dashboard/briefing?date=</c> and <c>.../summary?date=</c>.</summary>
    public static DateOnly ParseDate(string? date, DateOnly today)
    {
        if (string.IsNullOrWhiteSpace(date))
        {
            return today;
        }

        if (CalendarQueryValidator.TryParseDate(date, DashboardFieldNames.Date, out var parsed))
        {
            return parsed;
        }

        throw new ValidationException(new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            [DashboardFieldNames.Date] =
            [
                $"'{date}' is not a date. Use the format {CalendarQueryValidator.DateFormat} (for example 2026-12-08).",
            ],
        });
    }
}
