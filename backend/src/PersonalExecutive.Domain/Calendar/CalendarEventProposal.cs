namespace PersonalExecutive.Domain.Calendar;

/// <summary>
/// One event the user wants to create in Google Calendar, waiting for their approval (D-012). It
/// is the calendar equivalent of an email draft (D-011): nothing reaches Google until the user
/// approves it, and the approval is claimed once.
/// <para>
/// <see cref="GoogleEventId"/> and <see cref="HtmlLink"/> are only set when Google confirmed the
/// event (the id is the proposal's Guid in "N" format, chosen by us so an insert is idempotent);
/// <see cref="ErrorCode"/> is a short code, never a response body. <see cref="TimeZone"/> is the
/// IANA zone sent with the event's start and end.
/// </para>
/// </summary>
public sealed class CalendarEventProposal
{
    /// <summary>The longest <see cref="SourceRef"/> (a plan block reference fits easily).</summary>
    public const int SourceRefMaxLength = 100;

    public Guid Id { get; set; }

    public string Summary { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string? Location { get; set; }

    public DateTimeOffset Start { get; set; }

    public DateTimeOffset End { get; set; }

    /// <summary>The IANA zone of the event (the calendar's zone when the proposal was made).</summary>
    public string TimeZone { get; set; } = string.Empty;

    public CalendarProposalStatus Status { get; set; }

    /// <summary>The Google event id, only after Google confirmed the creation.</summary>
    public string? GoogleEventId { get; set; }

    /// <summary>Google's link to the created event, only after confirmation.</summary>
    public string? HtmlLink { get; set; }

    /// <summary>A short failure code (for example <c>calendar_500</c>), never a raw body.</summary>
    public string? ErrorCode { get; set; }

    /// <summary>Who proposed it: <c>user</c> today (an assistant tool would say <c>assistant</c>).</summary>
    public string Source { get; set; } = CalendarProposalSources.User;

    /// <summary>
    /// What this proposal was made from, when it was not typed by the user (D-016): for a daily
    /// plan block <c>plan:{planId:N}:{index}</c>. Null for a plain proposal. Unique when set, so
    /// one block can never have two proposals.
    /// </summary>
    public string? SourceRef { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }

    /// <summary>The id sent to Google: the Guid in "N" format (base32hex-compatible).</summary>
    public string GoogleEventIdForInsert => Id.ToString("N");
}

/// <summary>The values of <see cref="CalendarEventProposal.Source"/>.</summary>
public static class CalendarProposalSources
{
    public const string User = "user";

    public const string Assistant = "assistant";

    /// <summary>A block of an AI daily plan (D-016), proposed from the plan, never automatically.</summary>
    public const string Planner = "planner";
}
