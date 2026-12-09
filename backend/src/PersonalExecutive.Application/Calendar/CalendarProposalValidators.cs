using PersonalExecutive.Application.Common;

namespace PersonalExecutive.Application.Calendar;

/// <summary>The limits of an event proposal (D-012).</summary>
public static class CalendarProposalLimits
{
    public const int SummaryMaxLength = 200;

    public const int DescriptionMaxLength = 4000;

    public const int LocationMaxLength = 300;

    /// <summary>The longest event one proposal may create.</summary>
    public static readonly TimeSpan MaxDuration = TimeSpan.FromHours(24);

    /// <summary>How far in the future a proposal may start.</summary>
    public static readonly TimeSpan MaxStartAhead = TimeSpan.FromDays(2 * 365);
}

/// <summary>A proposal body after validation (trimmed, normalised).</summary>
public sealed record ValidatedProposalInput(
    string Summary,
    string? Description,
    string? Location,
    DateTimeOffset Start,
    DateTimeOffset End);

/// <summary>
/// Hand-written validator for an event proposal (no validation library). Every rule is checked,
/// every field error is collected and one <see cref="ValidationException"/> is thrown at the end,
/// so one 400 reports all problems at once (JSON type errors from the body reader included).
/// </summary>
public static class CalendarProposalValidators
{
    /// <summary>Validates the body of create/update. <paramref name="now"/> is the request time.</summary>
    public static ValidatedProposalInput Validate(
        CalendarProposalRequest request,
        DateTimeOffset now,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var (field, messages) in bindingErrors ?? new Dictionary<string, string[]>())
        {
            errors[field] = [.. messages];
        }

        var summary = request.Summary?.Trim();
        if (!errors.ContainsKey(CalendarFieldNames.Summary))
        {
            if (string.IsNullOrEmpty(summary))
            {
                Add(errors, CalendarFieldNames.Summary, "Summary is required.");
            }
            else if (summary.Length > CalendarProposalLimits.SummaryMaxLength)
            {
                Add(errors, CalendarFieldNames.Summary, $"Summary must be at most {CalendarProposalLimits.SummaryMaxLength} characters.");
            }
            else if (HasLineBreak(summary))
            {
                Add(errors, CalendarFieldNames.Summary, "Summary must not contain a line break.");
            }
        }

        var description = TrimToNull(request.Description);
        if (!errors.ContainsKey(CalendarFieldNames.Description) && description?.Length > CalendarProposalLimits.DescriptionMaxLength)
        {
            Add(errors, CalendarFieldNames.Description, $"Description must be at most {CalendarProposalLimits.DescriptionMaxLength} characters.");
        }

        var location = TrimToNull(request.Location);
        if (!errors.ContainsKey(CalendarFieldNames.Location))
        {
            if (location?.Length > CalendarProposalLimits.LocationMaxLength)
            {
                Add(errors, CalendarFieldNames.Location, $"Location must be at most {CalendarProposalLimits.LocationMaxLength} characters.");
            }
            else if (location is not null && HasLineBreak(location))
            {
                Add(errors, CalendarFieldNames.Location, "Location must not contain a line break.");
            }
        }

        var start = request.Start;
        var end = request.End;
        if (!errors.ContainsKey(CalendarFieldNames.Start))
        {
            if (start is null)
            {
                Add(errors, CalendarFieldNames.Start, "Start is required (RFC3339 with an offset).");
            }
            else if (start.Value > now + CalendarProposalLimits.MaxStartAhead)
            {
                Add(errors, CalendarFieldNames.Start, "Start must not be more than two years in the future.");
            }
        }

        if (!errors.ContainsKey(CalendarFieldNames.End))
        {
            if (end is null)
            {
                Add(errors, CalendarFieldNames.End, "End is required (RFC3339 with an offset).");
            }
            else if (start is not null)
            {
                if (end.Value <= start.Value)
                {
                    Add(errors, CalendarFieldNames.End, "End must be after the start.");
                }
                else if (end.Value - start.Value > CalendarProposalLimits.MaxDuration)
                {
                    Add(errors, CalendarFieldNames.End, "An event must be at most 24 hours long.");
                }
            }
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray(), StringComparer.Ordinal));
        }

        return new ValidatedProposalInput(summary!, description, location, start!.Value, end!.Value);
    }

    /// <summary>True when the text has a CR or LF.</summary>
    public static bool HasLineBreak(string text) =>
        text.Contains('\r', StringComparison.Ordinal) || text.Contains('\n', StringComparison.Ordinal);

    private static string? TrimToNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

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
