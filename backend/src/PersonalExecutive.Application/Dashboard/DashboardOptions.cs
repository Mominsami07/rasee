using System.Globalization;

namespace PersonalExecutive.Application.Dashboard;

/// <summary>
/// The Dashboard (daily planning) settings the Application layer needs, bound from
/// <c>Dashboard:*</c> in the API project (D-014). The working hours are local wall-clock times in
/// the plan's time zone: the free slots of a briefing are the gaps between busy intervals inside
/// <c>[WorkdayStart, WorkdayEnd)</c>.
/// </summary>
public sealed class DashboardOptions
{
    public const string SectionName = "Dashboard";

    public const string WorkdayStartKey = "Dashboard:WorkdayStart";

    public const string WorkdayEndKey = "Dashboard:WorkdayEnd";

    public const string DefaultWorkdayStart = "09:00";

    public const string DefaultWorkdayEnd = "17:00";

    /// <summary>The shortest gap that counts as a free slot (D-014).</summary>
    public static readonly TimeSpan MinimumSlot = TimeSpan.FromMinutes(15);

    /// <summary>The wall-clock start of the working day (HH:mm), default 09:00.</summary>
    public string WorkdayStart { get; set; } = DefaultWorkdayStart;

    /// <summary>The wall-clock end of the working day (HH:mm, exclusive), default 17:00.</summary>
    public string WorkdayEnd { get; set; } = DefaultWorkdayEnd;

    /// <summary>The parsed start, or null when the configured text is not a time.</summary>
    public TimeOnly? ParsedWorkdayStart => ParseTime(WorkdayStart);

    /// <summary>The parsed end, or null when the configured text is not a time.</summary>
    public TimeOnly? ParsedWorkdayEnd => ParseTime(WorkdayEnd);

    /// <summary>
    /// The working hours as parsed by startup validation (a bad value is a startup error, so
    /// this never falls back silently); defaults when the section is absent.
    /// </summary>
    public (TimeOnly Start, TimeOnly End) ResolveWorkday()
    {
        var start = ParsedWorkdayStart
            ?? throw new InvalidOperationException($"Configuration '{WorkdayStartKey}' is not an HH:mm time ('{WorkdayStart}').");
        var end = ParsedWorkdayEnd
            ?? throw new InvalidOperationException($"Configuration '{WorkdayEndKey}' is not an HH:mm time ('{WorkdayEnd}').");

        if (end <= start)
        {
            throw new InvalidOperationException($"Configuration '{WorkdayEndKey}' ({WorkdayEnd}) must be after '{WorkdayStartKey}' ({WorkdayStart}).");
        }

        return (start, end);
    }

    /// <summary>
    /// A strict <c>HH:mm</c> time of day ("9:00" is not accepted: one format, always).
    /// </summary>
    public static TimeOnly? ParseTime(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return TimeOnly.TryParseExact(
            value.Trim(),
            "HH:mm",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsed)
            ? parsed
            : null;
    }
}
