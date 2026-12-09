using System.ComponentModel.DataAnnotations;
using PersonalExecutive.Application.Calendar;

namespace PersonalExecutive.Application.Dashboard;

/// <summary>
/// The single time zone of D-014: "today", "overdue", "due today", the calendar day and the free
/// slots must all be computed in the same zone. The planning zone is the Calendar zone
/// (<c>Calendar:TimeZone</c>, empty = the machine's local zone); <c>App:TimeZone</c> (the clock's
/// zone) must resolve to the same zone, or the host fails to start with a message naming both
/// keys instead of quietly mixing two zones.
/// <para>
/// Both empty is today's setup: both resolve to the machine's local zone, so they are the same.
/// </para>
/// </summary>
public static class TimeZoneConsistency
{
    /// <summary>The configuration keys named in the error message.</summary>
    public const string AppKey = "App:TimeZone";

    public const string CalendarKey = CalendarTimeZone.ConfigurationKey;

    /// <summary>Null when both settings resolve to the same zone, the error message otherwise.</summary>
    public static string? Check(string? appTimeZoneId, string? calendarTimeZoneId)
    {
        TimeZoneInfo appZone;
        try
        {
            appZone = ResolveAppZone(appTimeZoneId);
        }
        catch (InvalidOperationException)
        {
            // An unknown App:TimeZone is already reported by its own options validation.
            return null;
        }

        TimeZoneInfo calendarZone;
        try
        {
            calendarZone = CalendarTimeZone.Resolve(calendarTimeZoneId);
        }
        catch (InvalidOperationException)
        {
            // An unknown Calendar:TimeZone is already reported by its own options validation.
            return null;
        }

        if (string.Equals(appZone.Id, calendarZone.Id, StringComparison.Ordinal))
        {
            return null;
        }

        return $"Configuration '{AppKey}' ('{Describe(appTimeZoneId, appZone)}') and '{CalendarKey}' "
            + $"('{Describe(calendarTimeZoneId, calendarZone)}') resolve to different time zones. "
            + "Daily planning uses one zone for today, overdue, the calendar day and the free slots: set both to the same zone (or leave both empty).";
    }

    /// <summary>Startup validation result of the same check.</summary>
    public static ValidationResult? Validate(string? appTimeZoneId, string? calendarTimeZoneId) =>
        Check(appTimeZoneId, calendarTimeZoneId) is { } message ? new ValidationResult(message) : ValidationResult.Success;

    /// <summary>
    /// The <c>App:TimeZone</c> resolution (the rule of the clock's zone): empty = the machine's
    /// local zone, a known id as it is, an IANA id mapped to its Windows id when the machine only
    /// carries the Windows database.
    /// </summary>
    public static TimeZoneInfo ResolveAppZone(string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            return TimeZoneInfo.Local;
        }

        var id = timeZoneId.Trim();
        if (TimeZoneInfo.TryFindSystemTimeZoneById(id, out var timeZone))
        {
            return timeZone;
        }

        if (TimeZoneInfo.TryConvertIanaIdToWindowsId(id, out var windowsId)
            && TimeZoneInfo.TryFindSystemTimeZoneById(windowsId, out timeZone))
        {
            return timeZone;
        }

        throw new InvalidOperationException(
            $"Configuration '{AppKey}' is not a known time zone id ('{id}'). Use an IANA id such as 'Europe/Berlin'.");
    }

    private static string Describe(string? configuredId, TimeZoneInfo zone) =>
        string.IsNullOrWhiteSpace(configuredId) ? $"{zone.Id}, empty means the machine's zone" : zone.Id;
}
