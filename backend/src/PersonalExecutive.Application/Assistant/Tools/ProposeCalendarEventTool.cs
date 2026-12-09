using System.Globalization;
using System.Text.Json;
using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Google;
using PersonalExecutive.Domain.Assistant;
using PersonalExecutive.Domain.Calendar;

namespace PersonalExecutive.Application.Assistant.Tools;

/// <summary>
/// <c>propose_calendar_event</c> (write: it only stores a local proposal row, nothing goes to
/// Google). The event is validated by <see cref="CalendarProposalValidators"/> (the same rules as
/// <c>POST /api/calendar/proposals</c>) and stored by
/// <see cref="ICalendarProposalService"/> with source <c>assistant</c> and status
/// <c>proposed</c>: approving it on the calendar page is the only path that creates the event in
/// Google (D-012).
/// <para>
/// The result carries the proposal id, its status, its times, the <b>number</b> of overlapping busy
/// events and whether the conflict check ran. The summaries of those events are never included:
/// that is calendar text and would go back to the model (D-009).
/// </para>
/// </summary>
public sealed class ProposeCalendarEventTool(
    ICalendarProposalService proposals,
    IGoogleConnectionRepository connections,
    GoogleOptions googleOptions,
    CalendarOptions calendarOptions) : IAssistantTool
{
    /// <summary>The exact message of a successful call: no event exists in Google yet.</summary>
    public const string SuccessMessage =
        "Event proposal saved. Nothing was added to Google Calendar yet: the user must review and approve it on the calendar page.";

    private readonly ICalendarProposalService _proposals = proposals ?? throw new ArgumentNullException(nameof(proposals));
    private readonly IGoogleConnectionRepository _connections = connections ?? throw new ArgumentNullException(nameof(connections));
    private readonly GoogleOptions _googleOptions = googleOptions ?? throw new ArgumentNullException(nameof(googleOptions));
    private readonly CalendarOptions _calendarOptions = calendarOptions ?? throw new ArgumentNullException(nameof(calendarOptions));

    /// <summary>The metadata of the tool (no dependencies): what the singleton catalogue holds.</summary>
    public static AssistantToolDefinition Definition { get; } = new(
        "propose_calendar_event",
        "Saves an event PROPOSAL in this app. It does not create anything in Google Calendar: the user reviews " +
        "and approves it on the calendar page. Use the calendar's time zone for the times and check the busy " +
        "times first (get_busy_times) when you need free time.",
        ToolSchema.Object()
            .RequiredString("summary", "The event title (1-200 characters, no line break).")
            .OptionalString("description", "The event description (at most 4000 characters) or null.")
            .OptionalString("location", "The location (at most 300 characters, no line break) or null.")
            .RequiredString("start", "The start, RFC3339 with an offset (for example 2026-03-24T10:00:00+01:00).")
            .RequiredString("end", "The end, RFC3339 with an offset; after the start and at most 24 hours later.")
            .ToJson(),
        ToolRisk.Write);

    public string Name => Definition.Name;

    public string Description => Definition.Description;

    public ToolRisk Risk => Definition.Risk;

    public string ParametersJson => Definition.ParametersJson;

    public async Task<ToolResult> ExecuteAsync(ToolArguments arguments, CancellationToken cancellationToken) =>
        await TaskToolHelpers.RunAsync(arguments, async () =>
        {
            var summary = arguments.RequiredString("summary");
            var description = arguments.OptionalString("description");
            var location = arguments.OptionalString("location");
            var start = ParseInstant(arguments, "start", arguments.RequiredString("start"));
            var end = ParseInstant(arguments, "end", arguments.RequiredString("end"));
            if (end is not null)
            {
                if (start is null)
                {
                    // The start is unreadable, so the range cannot be checked: say so instead of
                    // silently accepting the end.
                    arguments.Add("end", "End cannot be checked without a valid start.");
                }
                else if (end <= start)
                {
                    arguments.Add("end", "End must be after the start.");
                }
            }

            try
            {
                await CalendarToolHelpers.EnsureCalendarAllowedAsync(_connections, _googleOptions, cancellationToken);
            }
            catch (CalendarPermissionMissingException)
            {
                return CalendarToolHelpers.PermissionMissing();
            }

            // The REST validators (summary, description, location, start, end together). Argument
            // errors are passed to the service as binding errors so it merges them with its own
            // semantic errors: every field is reported once, all at once.
            var request = new CalendarProposalRequest
            {
                Summary = summary,
                Description = description,
                Location = location,
                Start = start,
                End = end,
            };

            var created = await _proposals.CreateAsync(
                request,
                CalendarProposalSources.Assistant,
                cancellationToken,
                arguments.HasErrors ? arguments.ToDictionary() : null);

            var timeZone = _calendarOptions.ResolveTimeZone();
            // The creation already read the calendar once for its conflict check: reuse that
            // result (the count only; the summaries of other events never go back to the model).
            var conflictCount = created.ConflictsWith.Count;
            var conflictCheck = created.ConflictCheck;

            var json = TaskToolHelpers.ToJson(writer =>
            {
                writer.WriteStartObject();
                writer.WriteString("proposalId", created.Id);
                writer.WriteString("status", "proposed");
                writer.WriteString("start", CalendarInstants.FormatDateTime(CalendarInstants.ToZone(created.Start, timeZone)));
                writer.WriteString("end", CalendarInstants.FormatDateTime(CalendarInstants.ToZone(created.End, timeZone)));
                writer.WriteNumber("conflictCount", conflictCount);
                writer.WriteString("conflictCheck", conflictCheck);
                writer.WriteEndObject();
            });

            return ToolResult.Success(TaskToolHelpers.Element(json), SuccessMessage);
        }, serviceMergesArgumentErrors: true);

    /// <summary>
    /// A required RFC3339 instant with an offset, or null with a field error. A value without an
    /// offset is refused (a local time is ambiguous) and the error carries the calendar's zone.
    /// </summary>
    private DateTimeOffset? ParseInstant(ToolArguments arguments, string field, string? value)
    {
        if (value is null || arguments.HasErrorFor(field))
        {
            return null;
        }

        if (DateTimeOffset.TryParse(value.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return parsed;
        }

        arguments.Add(
            field,
            $"'{value}' is not a date-time with an offset. Use RFC3339 with an offset in {_calendarOptions.ResolveIanaId()} (for example 2026-03-24T10:00:00+01:00).");
        return null;
    }
}
