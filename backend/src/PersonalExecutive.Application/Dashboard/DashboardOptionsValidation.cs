using System.ComponentModel.DataAnnotations;

namespace PersonalExecutive.Application.Dashboard;

/// <summary>
/// Startup validation of the Dashboard settings (D-014): both working hours must be valid
/// <c>HH:mm</c> times and the day must end after it starts. A bad value aborts the host with an
/// error naming the key, instead of silently computing free slots for a nonsense workday.
/// </summary>
public static class DashboardOptionsValidation
{
    /// <summary>Validates one WorkdayStart/WorkdayEnd pair; the result carries every error at once.</summary>
    public static ValidationResult? ValidateWorkday(string? workdayStart, string? workdayEnd)
    {
        var errors = new List<string>();

        var start = DashboardOptions.ParseTime(workdayStart);
        if (start is null)
        {
            errors.Add(
                $"Configuration '{DashboardOptions.WorkdayStartKey}' must be a time of day in the format HH:mm (for example 09:00), not '{workdayStart}'.");
        }

        var end = DashboardOptions.ParseTime(workdayEnd);
        if (end is null)
        {
            errors.Add(
                $"Configuration '{DashboardOptions.WorkdayEndKey}' must be a time of day in the format HH:mm (for example 17:00), not '{workdayEnd}'.");
        }

        if (start is not null && end is not null && end <= start)
        {
            errors.Add(
                $"Configuration '{DashboardOptions.WorkdayEndKey}' ({workdayEnd}) must be after '{DashboardOptions.WorkdayStartKey}' ({workdayStart}).");
        }

        return errors.Count == 0 ? ValidationResult.Success : new ValidationResult(string.Join(' ', errors));
    }
}
