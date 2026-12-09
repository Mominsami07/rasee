namespace PersonalExecutive.Application.Calendar;

/// <summary>What a client can say about its data (<c>fake</c> = demo data, <c>live</c> = Google).</summary>
public static class CalendarModes
{
    public const string Fake = "fake";

    public const string Live = "live";
}

/// <summary>
/// The Calendar calls of the app (D-012), implemented by <c>CalendarClient</c> (live,
/// Infrastructure) and <c>FakeCalendarClient</c> (demo data when Google is not configured).
/// <para>
/// Two reads and <b>one</b> write: <see cref="InsertEventAsync"/>. There is deliberately no update,
/// move or delete method: the granted scope would permit them, so this interface (and the guard
/// test over the source) is what prevents it. The insert is only called for an approved proposal
/// (<c>CalendarProposalService</c>). Every implementation reports <see cref="Mode"/>.
/// </para>
/// </summary>
public interface ICalendarClient
{
    /// <summary><c>fake</c> or <c>live</c> (see <see cref="CalendarModes"/>).</summary>
    string Mode { get; }

    /// <summary>
    /// Every event of the primary calendar that overlaps <c>[from, to)</c> (all pages,
    /// <c>singleEvents=true</c>, <c>orderBy=startTime</c>). Cancelled events are included: the
    /// caller filters them. Too many pages is a typed failure, never an endless loop.
    /// </summary>
    Task<IReadOnlyList<CalendarEvent>> ListEventsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    /// <summary>
    /// Creates one event (<c>POST calendars/primary/events</c>) and returns it as Google stored it.
    /// The client-chosen id makes the call idempotent: a second insert of the same id is a
    /// <see cref="CalendarEventAlreadyExistsException"/>.
    /// </summary>
    Task<CalendarEvent> InsertEventAsync(CalendarEventInsert insert, CancellationToken cancellationToken);

    /// <summary>One event by id, or null when Google has no such event (404).</summary>
    Task<CalendarEvent?> GetEventAsync(string id, CancellationToken cancellationToken);
}

/// <summary>
/// The one event this app may create (D-012). Exactly these fields reach Google: no attendees, no
/// recurrence, no conference data, no reminders.
/// </summary>
public sealed record CalendarEventInsert(
    string Id,
    string Summary,
    string? Description,
    string? Location,
    DateTimeOffset Start,
    DateTimeOffset End,
    string TimeZone);

/// <summary>
/// Calendar cannot serve the request right now (429, 5xx or unreachable). The API maps it to 503.
/// The message is safe to show: it never carries a response body or a URL.
/// </summary>
public sealed class CalendarUnavailableException : Exception
{
    public const string DefaultMessage = "Google Calendar is unavailable right now. Try again in a moment.";

    public CalendarUnavailableException(string message = DefaultMessage, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// The Calendar read went past the page limit (20 pages): the window is too large to read, so it
/// is refused with a typed error instead of looping forever. The API maps it to 503.
/// </summary>
public sealed class CalendarTooManyPagesException : Exception
{
    public const string DefaultMessage = "The calendar has too many events in this period to read them all.";

    public CalendarTooManyPagesException(string message = DefaultMessage)
        : base(message)
    {
    }
}

/// <summary>
/// Google answered a write with 409: an event with our client-chosen id already exists (for
/// example a retry after a timeout). The caller must read the event by id before claiming success.
/// </summary>
public sealed class CalendarEventAlreadyExistsException : Exception
{
    public const string DefaultMessage = "An event with this id already exists in Google Calendar.";

    public CalendarEventAlreadyExistsException(string eventId, Exception? innerException = null)
        : base(DefaultMessage, innerException)
    {
        EventId = eventId;
    }

    /// <summary>The id that already exists.</summary>
    public string EventId { get; }
}

/// <summary>
/// Google refused the request for a reason that is not a temporary outage (a 403, for example
/// <c>accessNotConfigured</c> while the Calendar API is disabled in the Cloud project). The
/// <see cref="ErrorCode"/> is Google's own <c>reason</c> code only, never a body or a message.
/// </summary>
public sealed class CalendarRequestException : Exception
{
    public const string DefaultMessage = "Google Calendar refused the request.";

    public CalendarRequestException(string errorCode, int statusCode, Exception? innerException = null)
        : base(DefaultMessage, innerException)
    {
        ErrorCode = errorCode;
        StatusCode = statusCode;
    }

    /// <summary>A short reason code (Google's <c>error.errors[].reason</c>, or a status word).</summary>
    public string ErrorCode { get; }

    /// <summary>The HTTP status Google answered with.</summary>
    public int StatusCode { get; }
}
