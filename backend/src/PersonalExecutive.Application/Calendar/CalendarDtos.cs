using PersonalExecutive.Domain.Calendar;

namespace PersonalExecutive.Application.Calendar;

// Request and response DTOs of the Calendar endpoints (camelCase on the wire). The request
// classes are mutable with init setters so JsonBodyReader can bind them field by field (every
// JSON type error at once).

/// <summary>Body of <c>POST /api/calendar/proposals</c> and <c>PUT /api/calendar/proposals/{id}</c>.</summary>
public sealed class CalendarProposalRequest
{
    public string? Summary { get; init; }

    public string? Description { get; init; }

    public string? Location { get; init; }

    /// <summary>RFC3339 with an offset (e.g. <c>2026-03-29T10:00:00+01:00</c>).</summary>
    public DateTimeOffset? Start { get; init; }

    /// <summary>RFC3339 with an offset; must be after <see cref="Start"/>.</summary>
    public DateTimeOffset? End { get; init; }
}

/// <summary>
/// One event in a day/week response. <see cref="Busy"/> is the conflict-relevant state,
/// <see cref="ConflictIds"/> the other busy events it overlaps, <see cref="MyResponseStatus"/> the
/// user's own attendee answer (declined events are listed but never busy).
/// </summary>
public sealed record CalendarEventSummary(
    string Id,
    string? Summary,
    string? Location,
    DateTimeOffset Start,
    DateTimeOffset End,
    bool AllDay,
    bool Busy,
    string Status,
    string? MyResponseStatus,
    string? HtmlLink,
    IReadOnlyList<string> ConflictIds);

/// <summary>One conflict: the two overlapping busy event ids and their overlap interval.</summary>
public sealed record CalendarConflictEntry(IReadOnlyList<string> EventIds, DateTimeOffset Start, DateTimeOffset End);

/// <summary>
/// <c>GET /api/calendar/day</c> and <c>GET /api/calendar/week</c>: the mode (<c>fake</c>/<c>live</c>),
/// the IANA zone the window was computed in, the window itself (local midnights with their
/// offsets) and the events and conflicts inside it. Cancelled events are never listed.
/// </summary>
public sealed record CalendarViewResponse(
    string Mode,
    string TimeZone,
    DateTimeOffset From,
    DateTimeOffset To,
    IReadOnlyList<CalendarEventSummary> Events,
    IReadOnlyList<CalendarConflictEntry> Conflicts);

/// <summary><c>GET /api/calendar/events/{id}</c>: one event with its plain-text description.</summary>
public sealed record CalendarEventResponse(string Mode, CalendarEventDetail Item);

/// <summary>One event, read: the list fields plus the plain-text description and the organizer flag.</summary>
public sealed record CalendarEventDetail(
    string Id,
    string Status,
    string? Summary,
    string? Description,
    string? Location,
    DateTimeOffset Start,
    DateTimeOffset End,
    bool AllDay,
    bool Busy,
    string Transparency,
    string? MyResponseStatus,
    bool OrganizerSelf,
    string? HtmlLink);

/// <summary>A busy event that overlaps a proposal (id and summary only).</summary>
public sealed record ProposalConflictEntry(string Id, string? Summary);

/// <summary>The values of the proposal's conflict check.</summary>
public static class ProposalConflictCheck
{
    /// <summary>The calendar was read: <see cref="CalendarProposalResponse.ConflictsWith"/> is complete.</summary>
    public const string Checked = "checked";

    /// <summary>Calendar could not be read: the list is empty and nothing is claimed about conflicts.</summary>
    public const string Unavailable = "unavailable";

    /// <summary>Nothing checked it (the proposal was already decided).</summary>
    public const string NotChecked = "not_checked";
}

/// <summary>
/// A proposal as the API returns it. <see cref="Status"/> is <c>proposed</c> until the user
/// approves it (then <c>created</c> or <c>failed</c>) or rejects it. <see cref="GoogleEventId"/>
/// and <see cref="HtmlLink"/> are only set when Google confirmed the event. The text fields are
/// the user's own input (never Google's untrusted event text).
/// </summary>
public sealed record CalendarProposalResponse(
    Guid Id,
    string Summary,
    string? Description,
    string? Location,
    DateTimeOffset Start,
    DateTimeOffset End,
    string TimeZone,
    CalendarProposalStatus Status,
    string? GoogleEventId,
    string? HtmlLink,
    string? ErrorCode,
    string Source,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<ProposalConflictEntry> ConflictsWith,
    string ConflictCheck);

/// <summary>The outcome of an approve/reject call.</summary>
public enum CalendarProposalFailure
{
    /// <summary>No proposal with that id (404).</summary>
    NotFound,

    /// <summary>Not proposed any more: already approved, created, failed or rejected (409).</summary>
    NotProposed,
}

/// <summary>
/// What an approve or reject call answers: the proposal's state and an honest message. After an
/// approve, <see cref="Status"/> is <c>created</c> only when Google confirmed the event (or the
/// event was found by its id); <c>failed</c> otherwise, with <see cref="ErrorCode"/> saying why
/// (never a raw body).
/// </summary>
public sealed record CalendarProposalDecisionResponse(
    Guid Id,
    CalendarProposalStatus Status,
    string? GoogleEventId,
    string? HtmlLink,
    string? ErrorCode,
    string Message);

/// <summary>The outcome of one decision: the response, or why there is none.</summary>
public sealed record CalendarProposalDecisionResult(
    CalendarProposalDecisionResponse? Response,
    CalendarProposalFailure? Failure)
{
    public static CalendarProposalDecisionResult Success(CalendarProposalDecisionResponse response) => new(response, null);

    public static CalendarProposalDecisionResult Fail(CalendarProposalFailure failure) => new(null, failure);
}
