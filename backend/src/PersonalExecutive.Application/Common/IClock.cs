namespace PersonalExecutive.Application.Common;

/// <summary>
/// The current time as seen by the application. <see cref="UtcNow"/> is the instant (UTC);
/// <see cref="Today"/> is the calendar date in the user's configured time zone
/// (<c>App:TimeZone</c>), which is what "overdue" and "due today" mean. <see cref="TimeZone"/> is
/// that zone itself, so text that mentions it (the assistant system prompt) can name it.
/// </summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }

    DateOnly Today { get; }

    TimeZoneInfo TimeZone { get; }
}
