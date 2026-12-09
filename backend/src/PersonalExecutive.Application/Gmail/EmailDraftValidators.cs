using System.Net.Mail;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Domain.Gmail;

namespace PersonalExecutive.Application.Gmail;

/// <summary>The field names of the email AI and draft errors (camelCase, like the JSON).</summary>
public static class EmailFieldNames
{
    public const string To = "to";
    public const string Subject = "subject";
    public const string Body = "body";
    public const string Title = "title";
    public const string DueDate = "dueDate";
    public const string Notes = "notes";
    public const string SourceMessageId = "sourceMessageId";
    public const string Status = "status";
}

/// <summary>What a draft may contain (also the limits of the AI suggestion).</summary>
public static class EmailDraftLimits
{
    public const int ToMaxLength = 320;

    public const int SubjectMaxLength = 250;

    public const int BodyMaxLength = 20_000;

    public const int NotesMaxLength = 4000;
}

/// <summary>
/// Hand-written validators for the draft and action-item endpoints (no validation library). Each
/// one checks every rule, collects every field error and throws one <see cref="ValidationException"/>
/// at the end, so one response reports all problems. JSON type errors found while reading the body
/// are merged in and a field is never reported twice.
/// </summary>
public static class EmailDraftValidators
{
    /// <summary>Body of <c>PUT /api/gmail/drafts/{id}</c>: to, subject, body.</summary>
    public static ValidatedDraftInput ValidateDraft(
        string? to,
        string? subject,
        string? body,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null)
    {
        var errors = new ValidationErrorCollector(bindingErrors);

        var trimmedTo = to?.Trim();
        if (!errors.HasErrorFor(EmailFieldNames.To))
        {
            if (string.IsNullOrEmpty(trimmedTo))
            {
                errors.Add(EmailFieldNames.To, "Recipient is required.");
            }
            else if (trimmedTo.Length > EmailDraftLimits.ToMaxLength)
            {
                errors.Add(EmailFieldNames.To, $"Recipient must be at most {EmailDraftLimits.ToMaxLength} characters.");
            }
            else if (HasLineBreak(trimmedTo))
            {
                errors.Add(EmailFieldNames.To, "Recipient must not contain a line break.");
            }
            else if (!IsSingleEmailAddress(trimmedTo))
            {
                errors.Add(EmailFieldNames.To, "Recipient must be one valid email address.");
            }
        }

        var trimmedSubject = subject?.Trim();
        if (!errors.HasErrorFor(EmailFieldNames.Subject))
        {
            if (string.IsNullOrEmpty(trimmedSubject))
            {
                errors.Add(EmailFieldNames.Subject, "Subject is required.");
            }
            else if (trimmedSubject.Length > EmailDraftLimits.SubjectMaxLength)
            {
                errors.Add(EmailFieldNames.Subject, $"Subject must be at most {EmailDraftLimits.SubjectMaxLength} characters.");
            }
            else if (HasLineBreak(trimmedSubject))
            {
                // A CR/LF would end the header and let the value inject another one.
                errors.Add(EmailFieldNames.Subject, "Subject must not contain a line break.");
            }
        }

        var trimmedBody = body?.Trim();
        if (!errors.HasErrorFor(EmailFieldNames.Body))
        {
            if (string.IsNullOrEmpty(trimmedBody))
            {
                errors.Add(EmailFieldNames.Body, "Body is required.");
            }
            else if (trimmedBody.Length > EmailDraftLimits.BodyMaxLength)
            {
                errors.Add(EmailFieldNames.Body, $"Body must be at most {EmailDraftLimits.BodyMaxLength} characters.");
            }
        }

        errors.ThrowIfAny();

        return new ValidatedDraftInput(trimmedTo!, trimmedSubject!, trimmedBody!);
    }

    /// <summary>
    /// Body of <c>POST /api/gmail/action-items/accept</c>: the task fields are validated with the
    /// Tasks validator (so accepting behaves exactly like creating a task), plus the source message
    /// id. Every error is reported at once.
    /// </summary>
    public static ValidatedAcceptedActionItem ValidateAcceptedActionItem(
        string? title,
        string? dueDate,
        string? notes,
        string? sourceMessageId,
        IReadOnlyDictionary<string, string[]>? bindingErrors = null)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var (field, messages) in bindingErrors ?? new Dictionary<string, string[]>())
        {
            errors[field] = messages;
        }

        ValidatedTaskInput? task = null;
        try
        {
            task = TaskValidators.ValidateTaskInput(
                title,
                notes,
                status: null,
                priority: null,
                dueDate,
                categoryId: null,
                categoryExists: true,
                bindingErrors: null);
        }
        catch (ValidationException exception)
        {
            foreach (var (field, messages) in exception.Errors)
            {
                errors.TryAdd(field, messages);
            }
        }

        var trimmedNotes = notes?.Trim();
        if (!errors.ContainsKey(EmailFieldNames.Notes) && trimmedNotes?.Length > EmailDraftLimits.NotesMaxLength)
        {
            errors[EmailFieldNames.Notes] = [$"Notes must be at most {EmailDraftLimits.NotesMaxLength} characters."];
        }

        var trimmedSource = sourceMessageId?.Trim();
        if (!errors.ContainsKey(EmailFieldNames.SourceMessageId))
        {
            if (string.IsNullOrEmpty(trimmedSource))
            {
                errors[EmailFieldNames.SourceMessageId] = ["Source message id is required."];
            }
            else if (!GmailIds.IsValid(trimmedSource))
            {
                errors[EmailFieldNames.SourceMessageId] = [$"Message ids are 1 to {GmailIds.MaxLength} characters of letters and digits."];
            }
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }

        return new ValidatedAcceptedActionItem(
            task!.Title,
            string.IsNullOrEmpty(trimmedNotes) ? null : trimmedNotes,
            task.DueDate,
            trimmedSource!);
    }

    /// <summary>
    /// Reads and validates the optional <c>status</c> query of <c>GET /api/gmail/drafts</c>: empty
    /// means every draft; an unknown value is a field error listing the allowed ones.
    /// </summary>
    public static EmailDraftStatus? ParseStatus(string? status, IReadOnlyDictionary<string, string[]>? bindingErrors = null)
    {
        var errors = new ValidationErrorCollector(bindingErrors);

        EmailDraftStatus? parsed = null;
        if (!errors.HasErrorFor(EmailFieldNames.Status) && !string.IsNullOrWhiteSpace(status))
        {
            var trimmed = status.Trim();
            if (!char.IsDigit(trimmed[0])
                && Enum.TryParse<EmailDraftStatus>(trimmed, ignoreCase: true, out var value)
                && Enum.IsDefined(value))
            {
                parsed = value;
            }
            else
            {
                errors.Add(
                    EmailFieldNames.Status,
                    $"Unknown draft status '{status}'. {EnumText.AllowedValuesMessage<EmailDraftStatus>()}");
            }
        }

        errors.ThrowIfAny();
        return parsed;
    }

    /// <summary>True when the text has a CR or LF (header injection, also inside an address).</summary>
    public static bool HasLineBreak(string text) =>
        text.Contains('\r', StringComparison.Ordinal) || text.Contains('\n', StringComparison.Ordinal);

    /// <summary>
    /// Exactly one plain address (no display name, no list, no comment): <see cref="MailAddress"/>
    /// must parse it and its address must be the input itself.
    /// </summary>
    public static bool IsSingleEmailAddress(string text)
    {
        if (HasLineBreak(text)
            || text.Contains(',', StringComparison.Ordinal)
            || text.Contains(';', StringComparison.Ordinal)
            || text.Contains('<', StringComparison.Ordinal)
            || text.Contains('>', StringComparison.Ordinal)
            || text.Any(char.IsWhiteSpace)
            || !MailAddress.TryCreate(text, out var parsed))
        {
            return false;
        }

        return string.Equals(parsed.Address, text, StringComparison.Ordinal)
               && parsed.Host.Contains('.', StringComparison.Ordinal);
    }
}

/// <summary>A draft body after validation.</summary>
public sealed record ValidatedDraftInput(string To, string Subject, string Body);

/// <summary>An accepted action item after validation (task fields and the source message).</summary>
public sealed record ValidatedAcceptedActionItem(string Title, string? Notes, DateOnly? DueDate, string SourceMessageId);
