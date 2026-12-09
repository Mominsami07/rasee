namespace PersonalExecutive.Application.Calendar;

/// <summary>
/// The two views of a proposal's instants. The store is PostgreSQL <c>timestamptz</c>, which Npgsql
/// only writes for a <see cref="DateTimeOffset"/> at offset zero, while the user's times naturally
/// carry their local offset (for example <c>2026-12-09T10:00:00+01:00</c>): every value is
/// normalised to UTC before it is stored, and converted back to <c>Calendar:TimeZone</c> when it is
/// answered. Both conversions keep the instant.
/// </summary>
public static class CalendarInstants
{
    /// <summary>The same instant at offset zero (what the store accepts).</summary>
    public static DateTimeOffset ToUtc(DateTimeOffset value) => value.ToUniversalTime();

    /// <summary>The same instant in the given zone (what the user sees).</summary>
    public static DateTimeOffset ToZone(DateTimeOffset value, TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(timeZone);
        return TimeZoneInfo.ConvertTime(value, timeZone);
    }

    /// <summary>
    /// The RFC3339 text of an instant with its offset (for example
    /// <c>2026-03-24T10:00:00+01:00</c>): what the API sends and receives and what a tool result shows.
    /// </summary>
    public static string FormatDateTime(DateTimeOffset value) =>
        value.ToString("o", System.Globalization.CultureInfo.InvariantCulture);
}
