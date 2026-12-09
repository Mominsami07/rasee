using System.Globalization;
using PersonalExecutive.Application.Common;

namespace PersonalExecutive.Application.Gmail;

/// <summary>The field names of the Gmail query string errors.</summary>
public static class GmailFieldNames
{
    public const string Query = "q";

    public const string Label = "label";

    public const string Max = "max";

    public const string PageToken = "pageToken";

    public const string Id = "id";
}

/// <summary>
/// Parses and validates the raw query string of <c>GET /api/gmail/messages</c>. Every invalid field
/// is collected and reported together in one <see cref="ValidationException"/> (a bad number does
/// not hide an unknown label), and defaults replace invalid values so a caller that catches the
/// exception never sees garbage.
/// </summary>
public static class GmailQueryValidator
{
    public static GmailListQuery Validate(string? query, string? label, string? max, string? pageToken)
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        string? search = null;
        if (!string.IsNullOrWhiteSpace(query))
        {
            search = query.Trim();
            if (search.Length > GmailListQuery.QueryMaxLength)
            {
                Add(errors, GmailFieldNames.Query, $"Search text must be at most {GmailListQuery.QueryMaxLength} characters.");
            }
        }

        var effectiveLabel = GmailLabels.Inbox;
        if (!string.IsNullOrWhiteSpace(label))
        {
            if (GmailLabels.IsFilterable(label))
            {
                effectiveLabel = label;
            }
            else
            {
                Add(
                    errors,
                    GmailFieldNames.Label,
                    $"Unknown label '{label}'. Allowed values: {string.Join(", ", GmailLabels.Filterable)}.");
            }
        }

        var maxResults = GmailListQuery.DefaultMaxResults;
        if (!string.IsNullOrWhiteSpace(max))
        {
            if (!int.TryParse(max.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            {
                Add(errors, GmailFieldNames.Max, "Must be a whole number.");
            }
            else if (parsed < GmailListQuery.MinMaxResults || parsed > GmailListQuery.MaxMaxResults)
            {
                Add(errors, GmailFieldNames.Max, $"Must be between {GmailListQuery.MinMaxResults} and {GmailListQuery.MaxMaxResults}.");
            }
            else
            {
                maxResults = parsed;
            }
        }

        string? continuation = null;
        if (!string.IsNullOrWhiteSpace(pageToken))
        {
            continuation = pageToken.Trim();
            if (continuation.Length > GmailListQuery.PageTokenMaxLength)
            {
                Add(errors, GmailFieldNames.PageToken, $"Page token must be at most {GmailListQuery.PageTokenMaxLength} characters.");
            }
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray(), StringComparer.Ordinal));
        }

        return new GmailListQuery(search, effectiveLabel, maxResults, continuation);
    }

    private static void Add(Dictionary<string, List<string>> errors, string field, string message)
    {
        if (!errors.TryGetValue(field, out var messages))
        {
            messages = [];
            errors[field] = messages;
        }

        messages.Add(message);
    }
}
