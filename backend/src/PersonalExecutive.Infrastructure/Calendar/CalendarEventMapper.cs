using System.Globalization;
using System.Text.Json;
using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Infrastructure.Gmail;

namespace PersonalExecutive.Infrastructure.Calendar;

/// <summary>
/// Maps Google Calendar event JSON to the app's models (D-012). Pure and unit tested, and shared
/// by the live and the fake client (the fake produces Google-shaped JSON, so both go through it).
/// <para>
/// It is deliberately forgiving: an unknown or missing field never throws, an event without a
/// readable start or end is <b>skipped</b> (returned as null by <see cref="ParseEvent"/>), and a
/// malformed body is an empty list. The <c>description</c> is reduced to plain text with the
/// Gmail text extractor's HTML-to-text (tags stripped, entities decoded, whitespace collapsed);
/// nothing here ever returns HTML.
/// </para>
/// </summary>
public static class CalendarEventMapper
{
    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>One page of <c>events.list</c>: the events it could read, and the next page token.</summary>
    public static (IReadOnlyList<CalendarEvent> Events, string? NextPageToken) ParseEventList(string? json)
    {
        if (!TryParseObject(json, out var root))
        {
            return ([], null);
        }

        var events = new List<CalendarEvent>();
        if (root.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in items.EnumerateArray())
            {
                if (ParseEvent(item) is { } parsed)
                {
                    events.Add(parsed);
                }
            }
        }

        return (events, ReadString(root, "nextPageToken"));
    }

    /// <summary>One event, or null when it has no readable start or end (it is skipped).</summary>
    public static CalendarEvent? ParseEvent(string? json) =>
        TryParseObject(json, out var root) ? ParseEvent(root) : null;

    /// <summary>One event, or null when it has no readable start or end.</summary>
    public static CalendarEvent? ParseEvent(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var id = ReadString(element, "id");
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        var (start, allDayFromStart) = ReadBoundary(element, "start");
        var (end, allDayFromEnd) = ReadBoundary(element, "end");
        if (start is null || end is null)
        {
            return null;
        }

        // An all-day event is one whose boundaries are dates; a mixed or inverted interval is
        // repaired (end never before start) instead of throwing.
        var allDay = allDayFromStart || allDayFromEnd;
        if (end.Value < start.Value || (allDay && end.Value == start.Value))
        {
            end = allDay ? start.Value.AddDays(1) : start.Value;
        }

        return new CalendarEvent(
            Id: id,
            Status: ReadString(element, "status") ?? CalendarEvent.StatusConfirmed,
            Summary: ReadText(element, "summary"),
            Description: ReadDescription(element),
            Location: ReadText(element, "location"),
            Start: start.Value,
            End: end.Value,
            AllDay: allDay,
            Transparency: ReadString(element, "transparency") ?? CalendarEvent.TransparencyOpaque,
            MyResponseStatus: ReadSelfResponseStatus(element),
            OrganizerSelf: ReadBool(element, "organizer"),
            HtmlLink: ReadString(element, "htmlLink"));
    }

    /// <summary>
    /// The description as plain text: HTML stripped with the Gmail extractor's rules, entities
    /// decoded and whitespace collapsed. Null when there is none.
    /// </summary>
    public static string? ReadDescription(JsonElement element)
    {
        var raw = ReadString(element, "description");
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var text = GmailTextExtractor.HtmlToText(raw);
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    /// <summary>
    /// The user's own response status: the <c>responseStatus</c> of the attendee with
    /// <c>self=true</c>, or null when there is no such attendee.
    /// </summary>
    public static string? ReadSelfResponseStatus(JsonElement element)
    {
        if (!element.TryGetProperty("attendees", out var attendees) || attendees.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var attendee in attendees.EnumerateArray())
        {
            if (attendee.ValueKind == JsonValueKind.Object
                && attendee.TryGetProperty("self", out var self)
                && self.ValueKind == JsonValueKind.True)
            {
                return ReadString(attendee, "responseStatus");
            }
        }

        return null;
    }

    /// <summary>True when the organizer of the event is the user (<c>organizer.self</c>).</summary>
    public static bool ReadOrganizerSelf(JsonElement element) => ReadBool(element, "organizer");

    /// <summary>
    /// Google's <c>error.errors[0].reason</c> of a failed response (for example
    /// <c>accessNotConfigured</c> or <c>rateLimitExceeded</c>), or null. Only the code is ever
    /// kept: the message may contain anything.
    /// </summary>
    public static string? ParseErrorReason(string? json)
    {
        if (!TryParseObject(json, out var root)
            || !root.TryGetProperty("error", out var error)
            || error.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (error.TryGetProperty("errors", out var errors)
            && errors.ValueKind == JsonValueKind.Array
            && errors.GetArrayLength() > 0
            && errors[0].ValueKind == JsonValueKind.Object)
        {
            var reason = ReadString(errors[0], "reason");
            if (!string.IsNullOrWhiteSpace(reason))
            {
                return reason;
            }
        }

        return ReadString(error, "status");
    }

    /// <summary>The RFC3339 text of a boundary with its offset (what the API sends and receives).</summary>
    public static string FormatDateTime(DateTimeOffset value) =>
        value.ToString("o", CultureInfo.InvariantCulture);

    private static (DateTimeOffset? Value, bool AllDay) ReadBoundary(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var boundary) || boundary.ValueKind != JsonValueKind.Object)
        {
            return (null, false);
        }

        var dateTime = ReadString(boundary, "dateTime");
        if (!string.IsNullOrWhiteSpace(dateTime))
        {
            return (DateTimeOffset.TryParse(dateTime, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
                    ? parsed
                    : null,
                false);
        }

        var date = ReadString(boundary, "date");
        if (!string.IsNullOrWhiteSpace(date)
            && DateOnly.TryParseExact(date, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            // An all-day boundary is a local date: midnight in the event's own zone when Google
            // names one, otherwise the machine's local offset for that date.
            var timeZone = ReadString(boundary, "timeZone");
            return (Midnight(day, timeZone), true);
        }

        return (null, false);
    }

    /// <summary>Local midnight of a date, in the named IANA zone when it resolves, else local.</summary>
    private static DateTimeOffset Midnight(DateOnly day, string? ianaTimeZone)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);

        TimeZoneInfo? zone = null;
        if (!string.IsNullOrWhiteSpace(ianaTimeZone))
        {
            if (TimeZoneInfo.TryFindSystemTimeZoneById(ianaTimeZone, out var direct))
            {
                zone = direct;
            }
            else if (TimeZoneInfo.TryConvertIanaIdToWindowsId(ianaTimeZone, out var windowsId)
                     && TimeZoneInfo.TryFindSystemTimeZoneById(windowsId, out var mapped))
            {
                zone = mapped;
            }
        }

        zone ??= TimeZoneInfo.Local;
        var offset = zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset);
    }

    private static bool ReadBool(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value)
        && value.ValueKind == JsonValueKind.Object
        && value.TryGetProperty("self", out var self)
        && self.ValueKind == JsonValueKind.True;

    private static string? ReadString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>A text field reduced to plain text (summary and location may carry HTML too).</summary>
    private static string? ReadText(JsonElement element, string property)
    {
        var raw = ReadString(element, property);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var text = GmailTextExtractor.HtmlToText(raw);
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    private static bool TryParseObject(string? json, out JsonElement root)
    {
        root = default;
        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            root = document.RootElement.Clone();
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
