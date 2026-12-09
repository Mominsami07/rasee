using System.Globalization;
using System.Text;
using System.Text.Json;
using PersonalExecutive.Application.Gmail;

namespace PersonalExecutive.Infrastructure.Gmail;

/// <summary>
/// Parses the documented Gmail JSON (docs/GOOGLE_API.md) into the app's models: a message list
/// response (<c>messages[]</c> with only id and threadId, plus <c>nextPageToken</c>), a full or
/// metadata message, a thread and a profile. Headers are read case-insensitively; a malformed
/// field is treated as missing (never an exception for the user).
/// <para>
/// The body never leaves this class as HTML: it always goes through
/// <see cref="GmailTextExtractor"/>.
/// </para>
/// </summary>
public static class GmailPayloadMapper
{
    /// <summary>The metadata headers the list view asks for and shows.</summary>
    public static IReadOnlyList<string> MetadataHeaders { get; } = ["From", "Subject", "Date"];

    /// <summary>The message ids of a list response, in Gmail's order.</summary>
    public static IReadOnlyList<string> ParseMessageIds(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("messages", out var messages) || messages.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return messages.EnumerateArray()
            .Select(message => GetString(message, "id"))
            .Where(id => !string.IsNullOrEmpty(id))
            .Select(id => id!)
            .ToArray();
    }

    public static string? ParseNextPageToken(string json)
    {
        using var document = JsonDocument.Parse(json);
        return GetString(document.RootElement, "nextPageToken");
    }

    /// <summary>Parses <c>GET /messages/{id}?format=full</c> (or metadata) into one message.</summary>
    public static GmailMessageDetail ParseMessage(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        var payload = root.TryGetProperty("payload", out var payloadElement) && payloadElement.ValueKind == JsonValueKind.Object
            ? ParsePart(payloadElement)
            : null;

        var labels = ParseLabels(root);
        var extracted = GmailTextExtractor.Extract(payload);

        return new GmailMessageDetail(
            Id: GetString(root, "id") ?? string.Empty,
            ThreadId: GetString(root, "threadId") ?? string.Empty,
            From: ParseSingleAddress(MimeHeader.Find(payload?.Headers, "From")),
            To: ParseAddressList(MimeHeader.Find(payload?.Headers, "To")),
            Cc: ParseAddressList(MimeHeader.Find(payload?.Headers, "Cc")),
            Subject: MimeHeader.Find(payload?.Headers, "Subject") ?? string.Empty,
            Date: ParseDate(GetString(root, "internalDate"), MimeHeader.Find(payload?.Headers, "Date")),
            // Gmail returns the snippet HTML-escaped ("You&#39;re"); it is shown as text, so decode it once.
            Snippet: System.Net.WebUtility.HtmlDecode(GetString(root, "snippet") ?? string.Empty),
            Labels: labels,
            Unread: EmailImportanceClassifier.IsUnread(labels),
            Importance: EmailImportanceClassifier.Classify(labels),
            BodyText: extracted.Text,
            BodySource: extracted.Source,
            BodyTruncated: extracted.Truncated,
            Attachments: GmailTextExtractor.Attachments(payload),

            // Only used to set In-Reply-To/References of a reply draft; never shown.
            MessageIdHeader: MimeHeader.Find(payload?.Headers, "Message-ID"));
    }

    /// <summary>Parses <c>GET /threads/{id}?format=full</c>: the messages, oldest first.</summary>
    public static GmailThread ParseThread(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        var messages = root.TryGetProperty("messages", out var messagesElement) && messagesElement.ValueKind == JsonValueKind.Array
            ? messagesElement.EnumerateArray().Select(message => ParseMessage(message.GetRawText())).ToList()
            : [];

        // Gmail returns a thread in order, but the contract is "oldest first": sort by date, keeping
        // the original order for equal dates.
        var ordered = messages
            .Select((message, index) => (message, index))
            .OrderBy(pair => pair.message.Date)
            .ThenBy(pair => pair.index)
            .Select(pair => pair.message)
            .ToArray();

        return new GmailThread(GetString(root, "id") ?? string.Empty, ordered);
    }

    /// <summary>Parses <c>GET /profile</c> (only the account address is used).</summary>
    public static GmailProfile ParseProfile(string json)
    {
        using var document = JsonDocument.Parse(json);
        var address = GetString(document.RootElement, "emailAddress") ?? string.Empty;
        return new GmailProfile(address);
    }

    /// <summary>
    /// The <c>id</c> of a draft creation response (<c>{"id":"...","message":{...}}</c>), or null when
    /// the answer does not carry one (then the draft is not known to exist and must not be reported
    /// as created).
    /// </summary>
    public static string? ParseDraftId(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var id = GetString(document.RootElement, "id");
            return string.IsNullOrWhiteSpace(id) ? null : id;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>One MessagePart node, recursively (headers, body, nested parts).</summary>
    public static MimePart ParsePart(JsonElement part)
    {
        var headers = part.TryGetProperty("headers", out var headersElement) && headersElement.ValueKind == JsonValueKind.Array
            ? headersElement.EnumerateArray()
                .Select(header => new MimeHeader(GetString(header, "name") ?? string.Empty, GetString(header, "value") ?? string.Empty))
                .ToArray()
            : [];

        var body = part.TryGetProperty("body", out var bodyElement) && bodyElement.ValueKind == JsonValueKind.Object
            ? new MimeBody(
                GetLong(bodyElement, "size") ?? 0,
                GetString(bodyElement, "data"),
                GetString(bodyElement, "attachmentId"))
            : new MimeBody(0, null);

        var parts = part.TryGetProperty("parts", out var partsElement) && partsElement.ValueKind == JsonValueKind.Array
            ? partsElement.EnumerateArray().Select(ParsePart).ToArray()
            : [];

        return new MimePart(
            GetString(part, "mimeType") ?? string.Empty,
            GetString(part, "filename") ?? string.Empty,
            headers,
            body,
            parts);
    }

    /// <summary>Builds one list item from a metadata message (headers and labels only).</summary>
    public static GmailListItem ToListItem(GmailMessageDetail metadata) =>
        new(
            metadata.Id,
            metadata.ThreadId,
            metadata.From,
            metadata.Subject,
            metadata.Date,
            metadata.Snippet,
            metadata.Labels,
            metadata.Unread,
            metadata.Importance);

    /// <summary>
    /// The message date: <c>internalDate</c> (epoch milliseconds, the arrival time, UTC) first,
    /// then the <c>Date</c> header, then <see cref="DateTimeOffset.MinValue"/>.
    /// </summary>
    public static DateTimeOffset ParseDate(string? internalDate, string? dateHeader)
    {
        if (!string.IsNullOrWhiteSpace(internalDate)
            && long.TryParse(internalDate.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var milliseconds))
        {
            return DateTimeOffset.FromUnixTimeMilliseconds(milliseconds).ToUniversalTime();
        }

        if (!string.IsNullOrWhiteSpace(dateHeader)
            && DateTimeOffset.TryParse(dateHeader, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
        {
            return parsed.ToUniversalTime();
        }

        return DateTimeOffset.MinValue;
    }

    /// <summary>
    /// One address from a header value (<c>Jane Doe &lt;jane@example.com&gt;</c> or
    /// <c>jane@example.com</c>). Without an address the result is empty (nothing is invented).
    /// </summary>
    public static GmailAddress ParseSingleAddress(string? value)
    {
        var addresses = ParseAddressList(value);
        return addresses.Count > 0 ? addresses[0] : new GmailAddress(string.Empty, string.Empty);
    }

    /// <summary>
    /// A comma-separated header value into addresses, keeping the display name when there is one
    /// (<c>"Doe, Jane" &lt;jane@example.com&gt;</c> keeps the quoted name together, quotes removed).
    /// </summary>
    public static IReadOnlyList<GmailAddress> ParseAddressList(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        var addresses = new List<GmailAddress>();
        foreach (var chunk in SplitAddresses(value))
        {
            var trimmed = chunk.Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }

            var open = trimmed.LastIndexOf('<');
            var close = trimmed.LastIndexOf('>');
            if (open >= 0 && close > open)
            {
                var name = Unquote(trimmed[..open].Trim());
                var address = trimmed[(open + 1)..close].Trim();
                if (address.Length > 0)
                {
                    addresses.Add(new GmailAddress(name, address));
                }

                continue;
            }

            addresses.Add(new GmailAddress(string.Empty, trimmed));
        }

        return addresses;
    }

    private static IEnumerable<string> SplitAddresses(string value)
    {
        var current = new StringBuilder();
        var inQuotes = false;
        var inAngle = false;

        foreach (var character in value)
        {
            switch (character)
            {
                case '"':
                    inQuotes = !inQuotes;
                    current.Append(character);
                    break;
                case '<' when !inQuotes:
                    inAngle = true;
                    current.Append(character);
                    break;
                case '>' when !inQuotes:
                    inAngle = false;
                    current.Append(character);
                    break;
                case ',' when !inQuotes && !inAngle:
                    yield return current.ToString();
                    current.Clear();
                    break;
                default:
                    current.Append(character);
                    break;
            }
        }

        if (current.Length > 0)
        {
            yield return current.ToString();
        }
    }

    private static string Unquote(string value) =>
        value.Length >= 2 && value[0] == '"' && value[^1] == '"' ? value[1..^1] : value;

    private static IReadOnlyList<string> ParseLabels(JsonElement root) =>
        root.TryGetProperty("labelIds", out var labels) && labels.ValueKind == JsonValueKind.Array
            ? labels.EnumerateArray()
                .Where(label => label.ValueKind == JsonValueKind.String)
                .Select(label => label.GetString()!)
                .ToArray()
            : [];

    private static string? GetString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static long? GetLong(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number)
            ? number
            : null;
}
