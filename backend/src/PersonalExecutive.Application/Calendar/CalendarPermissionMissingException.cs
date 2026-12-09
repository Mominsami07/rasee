namespace PersonalExecutive.Application.Calendar;

/// <summary>
/// The stored Google connection was granted without the Calendar scope (a Gmail-only consent),
/// so no Calendar call may be made (D-012). The API maps it to a 409 problem details with the
/// code <c>calendar_permission_missing</c>; it is never a 500 and never a silent empty calendar.
/// </summary>
public sealed class CalendarPermissionMissingException : Exception
{
    /// <summary>The machine-readable code of the problem details.</summary>
    public const string Code = "calendar_permission_missing";

    public const string DefaultMessage = "Reconnect Google to allow Calendar.";

    /// <summary>The code as it appears in the problem details (<c>code</c> and the end of <c>type</c>).</summary>
    public const string ProblemCode = CalendarProblemCodes.PermissionMissing;

    public CalendarPermissionMissingException(string message = DefaultMessage)
        : base(message)
    {
    }
}
