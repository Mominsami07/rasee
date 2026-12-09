using System.Globalization;
using System.Text.Json;
using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Google;
using PersonalExecutive.Domain.Assistant;

namespace PersonalExecutive.Application.Assistant.Tools;

/// <summary>
/// <c>get_busy_times</c> (read): the busy intervals of the primary calendar for a range of whole
/// days, <b>times only</b> (D-009, D-012). Calendar text (summary, description, location,
/// attendees, links, ids) is untrusted and never goes back to a model call that has tools, so the
/// result carries just the zone, the range and merged <c>{start, end}</c> pairs, computed with the
/// same busy rule as the conflict check (<see cref="CalendarBusyIntervals"/> over
/// <see cref="CalendarConflicts"/>).
/// </summary>
public sealed class GetBusyTimesTool(
    ICalendarClient calendarClient,
    IGoogleConnectionRepository connections,
    GoogleOptions googleOptions,
    CalendarOptions calendarOptions) : IAssistantTool
{
    /// <summary>The longest range one call may read.</summary>
    public const int MaxDays = 14;

    private readonly ICalendarClient _calendarClient = calendarClient ?? throw new ArgumentNullException(nameof(calendarClient));
    private readonly IGoogleConnectionRepository _connections = connections ?? throw new ArgumentNullException(nameof(connections));
    private readonly GoogleOptions _googleOptions = googleOptions ?? throw new ArgumentNullException(nameof(googleOptions));
    private readonly CalendarOptions _calendarOptions = calendarOptions ?? throw new ArgumentNullException(nameof(calendarOptions));

    /// <summary>The metadata of the tool (no dependencies): what the singleton catalogue holds.</summary>
    public static AssistantToolDefinition Definition { get; } = new(
        "get_busy_times",
        "Reads the busy times of the user's calendar for a range of days (at most 14). It returns only merged " +
        "busy intervals as {start, end} with the calendar's time zone: never event titles, descriptions, " +
        "locations, attendees or ids. Use it to find free time before proposing an event.",
        ToolSchema.Object()
            .RequiredString("from", "The first day (yyyy-MM-dd), inclusive.")
            .RequiredString("to", "The last day (yyyy-MM-dd), inclusive; not before from and at most 14 days after it.")
            .ToJson(),
        ToolRisk.Read);

    public string Name => Definition.Name;

    public string Description => Definition.Description;

    public ToolRisk Risk => Definition.Risk;

    public string ParametersJson => Definition.ParametersJson;

    public async Task<ToolResult> ExecuteAsync(ToolArguments arguments, CancellationToken cancellationToken) =>
        await TaskToolHelpers.RunAsync(arguments, async () =>
        {
            var fromText = arguments.RequiredString("from");
            var toText = arguments.RequiredString("to");

            var from = ParseDay(arguments, "from", fromText);
            var to = ParseDay(arguments, "to", toText);
            if (from is not null && to is not null)
            {
                if (to < from)
                {
                    arguments.Add("to", "The end day must not be before the start day.");
                }
                else if (to.Value.DayNumber - from.Value.DayNumber + 1 > MaxDays)
                {
                    arguments.Add("to", $"The range must be at most {MaxDays} days.");
                }
            }

            arguments.ThrowIfAny();

            try
            {
                await CalendarToolHelpers.EnsureCalendarAllowedAsync(_connections, _googleOptions, cancellationToken);
            }
            catch (CalendarPermissionMissingException)
            {
                return CalendarToolHelpers.PermissionMissing();
            }

            var timeZone = _calendarOptions.ResolveTimeZone();
            var window = CalendarWindows.Day(from!.Value, timeZone) with
            {
                LastDay = to!.Value,
                To = CalendarWindows.Midnight(to.Value.AddDays(1), timeZone),
            };

            IReadOnlyList<CalendarEvent> events;
            try
            {
                events = await _calendarClient.ListEventsAsync(window.From, window.To, cancellationToken);
            }
            catch (CalendarPermissionMissingException)
            {
                return CalendarToolHelpers.PermissionMissing();
            }
            catch (Exception exception) when (
                exception is CalendarUnavailableException
                    or CalendarTooManyPagesException
                    or CalendarRequestException
                    or GoogleReconnectRequiredException
                    or GoogleNotConfiguredException
                    or GoogleTokenException)
            {
                return CalendarToolHelpers.Unavailable();
            }

            // In the calendar's zone every instant carries that zone's offset (also across a DST change).
            var busy = CalendarBusyIntervals.Merge(events, window.From, window.To);

            var json = TaskToolHelpers.ToJson(writer =>
            {
                writer.WriteStartObject();
                writer.WriteString("timeZone", CalendarTimeZone.IanaId(timeZone));
                writer.WriteString("from", from.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                writer.WriteString("to", to.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                writer.WriteStartArray("busy");
                foreach (var interval in busy)
                {
                    writer.WriteStartObject();
                    writer.WriteString("start", CalendarInstants.FormatDateTime(CalendarInstants.ToZone(interval.Start, timeZone)));
                    writer.WriteString("end", CalendarInstants.FormatDateTime(CalendarInstants.ToZone(interval.End, timeZone)));
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            });

            var message = busy.Count == 0
                ? "No busy time in that range."
                : $"{busy.Count} busy interval(s) in that range.";

            return ToolResult.Success(TaskToolHelpers.Element(json), message);
        });

    /// <summary>A strict <c>yyyy-MM-dd</c> day, or null with a field error.</summary>
    private static DateOnly? ParseDay(ToolArguments arguments, string field, string? value)
    {
        if (value is null || arguments.HasErrorFor(field))
        {
            return null;
        }

        if (DateOnly.TryParseExact(value.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return parsed;
        }

        arguments.Add(field, $"'{value}' is not a date. Use the format yyyy-MM-dd.");
        return null;
    }
}
