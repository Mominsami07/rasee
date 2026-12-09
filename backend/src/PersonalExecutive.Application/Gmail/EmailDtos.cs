using PersonalExecutive.Domain.Gmail;

namespace PersonalExecutive.Application.Gmail;

// Request and response DTOs of the email AI and draft endpoints (camelCase on the wire). The
// request classes are mutable with init setters so JsonBodyReader can bind them field by field
// (every JSON type error at once).

/// <summary>Body of <c>PUT /api/gmail/drafts/{id}</c>.</summary>
public sealed class UpdateEmailDraftRequest
{
    public string? To { get; init; }

    public string? Subject { get; init; }

    public string? Body { get; init; }
}

/// <summary>Body of <c>POST /api/gmail/action-items/accept</c> (the user's explicit approval).</summary>
public sealed class AcceptActionItemRequest
{
    public string? Title { get; init; }

    public string? DueDate { get; init; }

    public string? Notes { get; init; }

    public string? SourceMessageId { get; init; }
}

/// <summary>A stored summary: the text, the model, when it was made and the client's mode.</summary>
public sealed record EmailSummaryResponse(string Summary, string Model, DateTimeOffset CreatedAt, string Mode);

/// <summary>One proposed action item (nothing exists until it is accepted).</summary>
public sealed record ActionItemDto(string Title, string? DueDate, string? Notes);

/// <summary>The proposals of one message and the client's mode.</summary>
public sealed record ActionItemsResponse(IReadOnlyList<ActionItemDto> Items, string Mode);

/// <summary>
/// A draft as returned by the API. <see cref="Status"/> is <c>proposed</c> until the user approves
/// (then <c>created</c> or <c>failed</c>) or rejects it. <see cref="Body"/> is the AI suggestion or
/// the user's edit; it is never sent by this app.
/// </summary>
public sealed record EmailDraftResponse(
    Guid Id,
    string ThreadId,
    string InReplyToMessageId,
    string To,
    string Subject,
    string Body,
    EmailDraftStatus Status,
    DateTimeOffset CreatedAt);

/// <summary>The outcome of an approve/reject call.</summary>
public enum EmailDraftFailure
{
    /// <summary>No draft with that id (404).</summary>
    NotFound,

    /// <summary>Not proposed any more: already approved, created, failed or rejected (409).</summary>
    NotProposed,
}

/// <summary>
/// What an approve or reject call answers: the draft's state and an honest message. After an
/// approve, <see cref="Status"/> is <c>created</c> only when Gmail confirmed the draft (with its
/// Gmail id), <c>failed</c> when it did not (<see cref="ErrorCode"/> says why, never a raw body).
/// </summary>
public sealed record EmailDraftDecisionResponse(
    Guid Id,
    EmailDraftStatus Status,
    string? GmailDraftId,
    string? ErrorCode,
    string Message);

/// <summary>The outcome of one decision: the response, or why there is none.</summary>
public sealed record EmailDraftDecisionResult(EmailDraftDecisionResponse? Response, EmailDraftFailure? Failure)
{
    public static EmailDraftDecisionResult Success(EmailDraftDecisionResponse response) => new(response, null);

    public static EmailDraftDecisionResult Fail(EmailDraftFailure failure) => new(null, failure);
}
