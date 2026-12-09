using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Google;

namespace PersonalExecutive.Application.Assistant.Tools;

/// <summary>
/// Shared pieces of the calendar tools: the per-feature scope check (the one
/// <see cref="CalendarService"/> makes, reused here so a tool never calls Google without the
/// Calendar scope) and the fixed failed results for Calendar.
/// </summary>
internal static class CalendarToolHelpers
{
    /// <summary>
    /// The code of a failed result when the Calendar scope is missing from the stored grant
    /// (the same code as the REST API's 409 problem).
    /// </summary>
    public const string PermissionMissingCode = CalendarPermissionMissingException.Code;

    public const string PermissionMissingMessage = "Calendar is not allowed yet. Reconnect Google to allow it.";

    public const string UnavailableMessage = "Google Calendar is unavailable right now. Try again in a moment.";

    /// <summary>
    /// Throws <see cref="CalendarPermissionMissingException"/> when the stored grant lacks the
    /// Calendar scope, <b>before</b> any Google call. In fake mode (no client id) there is nothing
    /// to check, exactly like <see cref="CalendarService"/>.
    /// </summary>
    public static async Task EnsureCalendarAllowedAsync(
        IGoogleConnectionRepository connections,
        GoogleOptions googleOptions,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connections);
        ArgumentNullException.ThrowIfNull(googleOptions);

        if (!googleOptions.IsConfigured)
        {
            return;
        }

        var connection = await connections.GetAsync(cancellationToken);
        if (connection is null || !GoogleScopes.Grants(connection.Scopes, GoogleScopes.Calendar))
        {
            throw new CalendarPermissionMissingException();
        }
    }

    /// <summary>The failed result of a missing Calendar permission (no calendar call was made).</summary>
    public static ToolResult PermissionMissing() =>
        ToolResult.Failed(
            PermissionMissingMessage,
            new Dictionary<string, string[]>(StringComparer.Ordinal) { [PermissionMissingCode] = [PermissionMissingMessage] });

    /// <summary>The failed result of an unavailable or refused Calendar (never the exception text).</summary>
    public static ToolResult Unavailable() => ToolResult.Failed(UnavailableMessage);
}
