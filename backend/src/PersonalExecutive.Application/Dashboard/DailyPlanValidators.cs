using System.Globalization;
using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Tasks;

namespace PersonalExecutive.Application.Dashboard;

/// <summary>
/// Hand-written validator for the body of <c>POST /api/dashboard/plans</c> (no validation library).
/// It collects every field error and throws one <see cref="ValidationException"/> at the end, so a
/// single 400 reports them all; JSON type errors found while reading the body are merged in and
/// the field is never reported twice.
/// <para>
/// The date is optional (empty = today in the planning zone), otherwise a strict
/// <c>yyyy-MM-dd</c> that is today or later: a past day cannot be planned any more (its free slots
/// are empty by definition).
/// </para>
/// </summary>
public static class DailyPlanValidators
{
    /// <summary>The date of a plan request: parsed, not in the past.</summary>
    public static DateOnly ValidatePlanDate(
        string? date,
        DateOnly today,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null)
    {
        var errors = new ValidationErrorCollector(bindingErrors);

        DateOnly? parsed = null;
        if (!errors.HasErrorFor(DashboardFieldNames.Date))
        {
            if (string.IsNullOrWhiteSpace(date))
            {
                parsed = today;
            }
            else if (!DateOnly.TryParseExact(date.Trim(), CalendarQueryValidator.DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var value))
            {
                errors.Add(
                    DashboardFieldNames.Date,
                    $"'{date}' is not a date. Use the format {CalendarQueryValidator.DateFormat} (for example 2026-12-08).");
            }
            else if (value < today)
            {
                errors.Add(
                    DashboardFieldNames.Date,
                    $"A plan cannot be made for a past date: '{date}' is before today ({today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}).");
            }
            else
            {
                parsed = value;
            }
        }

        errors.ThrowIfAny();
        return parsed!.Value;
    }
}
