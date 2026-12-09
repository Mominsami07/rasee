using PersonalExecutive.Api.Modules;
using PersonalExecutive.Api.Modules.Assistant;
using PersonalExecutive.Application.Assistant;
using PersonalExecutive.Application.Gmail;
using PersonalExecutive.Application.Tasks;

namespace PersonalExecutive.Api.Modules.Gmail;

/// <summary>
/// The email AI and draft endpoints of <c>/api/gmail</c> (D-009, D-011). The AI calls go through
/// <see cref="EmailAiService"/> (no tools); a draft reaches Gmail only through
/// <c>POST /drafts/{id}/approve</c>. Endpoints translate HTTP to application calls; validation is in
/// the Application layer (all field errors at once) and the provider failures are mapped like the
/// assistant's (503/502, never 500).
/// </summary>
public static class GmailAiEndpoints
{
    public static RouteGroupBuilder MapGmailAiEndpoints(this RouteGroupBuilder group)
    {
        ArgumentNullException.ThrowIfNull(group);

        group.MapPost("/messages/{id}/summary", SummarizeMessageAsync)
            .WithName("SummarizeGmailMessage")
            .WithSummary("Summarizes one message with the AI (no tools) and stores the summary.")
            .Produces<EmailSummaryResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapGet("/messages/{id}/summary", GetMessageSummaryAsync)
            .WithName("GetGmailMessageSummary")
            .WithSummary("The latest stored summary of one message.")
            .Produces<EmailSummaryResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/threads/{id}/summary", SummarizeThreadAsync)
            .WithName("SummarizeGmailThread")
            .WithSummary("Summarizes one thread with the AI (no tools) and stores the summary.")
            .Produces<EmailSummaryResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapGet("/threads/{id}/summary", GetThreadSummaryAsync)
            .WithName("GetGmailThreadSummary")
            .WithSummary("The latest stored summary of one thread.")
            .Produces<EmailSummaryResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/messages/{id}/action-items", ProposeActionItemsAsync)
            .WithName("ProposeGmailActionItems")
            .WithSummary("Proposes action items of one message as JSON (nothing is stored or created).")
            .Produces<ActionItemsResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapPost("/action-items/accept", AcceptActionItemAsync)
            .WithName("AcceptGmailActionItem")
            .WithSummary("Accepts one proposed action item: creates exactly one task.")
            .Produces<TaskResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem();

        group.MapPost("/messages/{id}/reply-draft", SuggestReplyDraftAsync)
            .WithName("SuggestGmailReplyDraft")
            .WithSummary("Suggests a reply draft (status proposed; nothing is sent to Gmail).")
            .Produces<EmailDraftResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapGet("/drafts", ListDraftsAsync)
            .WithName("ListEmailDrafts")
            .WithSummary("Lists the local drafts, newest first, optionally filtered by status.")
            .Produces<IReadOnlyList<EmailDraftResponse>>()
            .ProducesValidationProblem();

        group.MapGet("/drafts/{id:guid}", GetDraftAsync)
            .WithName("GetEmailDraft")
            .Produces<EmailDraftResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/drafts/{id:guid}", UpdateDraftAsync)
            .WithName("UpdateEmailDraft")
            .WithSummary("Edits a proposed draft (to, subject, body); every field error at once.")
            .Produces<EmailDraftResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/drafts/{id:guid}/approve", ApproveDraftAsync)
            .WithName("ApproveEmailDraft")
            .WithSummary("Creates the Gmail draft exactly once (it is never sent).")
            .Produces<EmailDraftDecisionResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/drafts/{id:guid}/reject", RejectDraftAsync)
            .WithName("RejectEmailDraft")
            .WithSummary("Rejects a proposed draft: nothing is created in Gmail.")
            .Produces<EmailDraftDecisionResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return group;
    }

    private static async Task<IResult> SummarizeMessageAsync(
        string id,
        IEmailAiAppService emailAi,
        CancellationToken cancellationToken) =>
        await WithEmailErrors(async () => TypedResults.Ok(await emailAi.SummarizeMessageAsync(id, cancellationToken)));

    private static async Task<IResult> SummarizeThreadAsync(
        string id,
        IEmailAiAppService emailAi,
        CancellationToken cancellationToken) =>
        await WithEmailErrors(async () => TypedResults.Ok(await emailAi.SummarizeThreadAsync(id, cancellationToken)));

    private static async Task<IResult> GetMessageSummaryAsync(
        string id,
        IEmailAiAppService emailAi,
        CancellationToken cancellationToken)
    {
        var summary = await emailAi.GetMessageSummaryAsync(id, cancellationToken);
        return summary is null ? SummaryNotFound("Message", id) : TypedResults.Ok(summary);
    }

    private static async Task<IResult> GetThreadSummaryAsync(
        string id,
        IEmailAiAppService emailAi,
        CancellationToken cancellationToken)
    {
        var summary = await emailAi.GetThreadSummaryAsync(id, cancellationToken);
        return summary is null ? SummaryNotFound("Thread", id) : TypedResults.Ok(summary);
    }

    private static async Task<IResult> ProposeActionItemsAsync(
        string id,
        IEmailAiAppService emailAi,
        CancellationToken cancellationToken) =>
        await WithEmailErrors(async () => TypedResults.Ok(await emailAi.ProposeActionItemsAsync(id, cancellationToken)));

    private static async Task<IResult> AcceptActionItemAsync(
        HttpRequest request,
        IActionItemService actionItems,
        CancellationToken cancellationToken)
    {
        var body = await JsonBodyReader.ReadAsync<AcceptActionItemRequest>(request, cancellationToken);
        var task = await actionItems.AcceptAsync(body.Value ?? new AcceptActionItemRequest(), cancellationToken, body.Errors);
        return TypedResults.Created($"/api/tasks/{task.Id}", task);
    }

    private static async Task<IResult> SuggestReplyDraftAsync(
        string id,
        IEmailAiAppService emailAi,
        CancellationToken cancellationToken) =>
        await WithEmailErrors(async () =>
        {
            var draft = await emailAi.SuggestReplyDraftAsync(id, cancellationToken);
            return TypedResults.Created($"/api/gmail/drafts/{draft.Id}", draft);
        });

    private static async Task<IResult> ListDraftsAsync(
        string? status,
        IEmailDraftService drafts,
        CancellationToken cancellationToken)
    {
        var parsed = EmailDraftValidators.ParseStatus(status);
        return TypedResults.Ok(await drafts.ListAsync(parsed, cancellationToken));
    }

    private static async Task<IResult> GetDraftAsync(Guid id, IEmailDraftService drafts, CancellationToken cancellationToken)
    {
        var draft = await drafts.GetAsync(id, cancellationToken);
        return draft is null ? DraftNotFound(id) : TypedResults.Ok(draft);
    }

    private static async Task<IResult> UpdateDraftAsync(
        Guid id,
        HttpRequest request,
        IEmailDraftService drafts,
        CancellationToken cancellationToken)
    {
        var body = await JsonBodyReader.ReadAsync<UpdateEmailDraftRequest>(request, cancellationToken);

        try
        {
            var updated = await drafts.UpdateAsync(id, body.Value ?? new UpdateEmailDraftRequest(), cancellationToken, body.Errors);
            return updated is null ? DraftNotFound(id) : TypedResults.Ok(updated);
        }
        catch (EmailDraftNotProposedException exception)
        {
            return DraftNotProposed(exception.Message);
        }
    }

    private static async Task<IResult> ApproveDraftAsync(Guid id, IEmailDraftService drafts, CancellationToken cancellationToken) =>
        DecisionResult(await drafts.ApproveAsync(id, cancellationToken), id);

    private static async Task<IResult> RejectDraftAsync(Guid id, IEmailDraftService drafts, CancellationToken cancellationToken) =>
        DecisionResult(await drafts.RejectAsync(id, cancellationToken), id);

    private static IResult DecisionResult(EmailDraftDecisionResult result, Guid id) =>
        result.Response is { } response
            ? TypedResults.Ok(response)
            : result.Failure == EmailDraftFailure.NotFound
                ? DraftNotFound(id)
                : DraftNotProposed("The draft was already approved or rejected; it cannot be decided again.");

    /// <summary>
    /// Maps the email AI failures: a provider failure like the assistant (503/502), an unreadable
    /// model answer as a 502 with the fixed title (nothing is stored), a missing message or thread
    /// as a 404, and the Gmail/Google failures like the read endpoints (409/503).
    /// </summary>
    internal static async Task<IResult> WithEmailErrors(Func<Task<IResult>> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        try
        {
            return await action();
        }
        catch (AiProviderException exception)
        {
            return AiProviderProblemMapping.ToProblem(exception);
        }
        catch (EmailAiAnswerException)
        {
            return TypedResults.Problem(
                title: EmailAiAnswerException.SafeMessage,
                detail: "The AI returned an answer this app could not read. Nothing was stored; try again.",
                statusCode: StatusCodes.Status502BadGateway);
        }
        catch (GmailNotFoundException exception)
        {
            return TypedResults.Problem(
                title: "Email not found.",
                detail: exception.Message,
                statusCode: StatusCodes.Status404NotFound);
        }
        catch (Exception exception) when (GmailEndpoints.MapGmailException(exception) is { } mapped)
        {
            return mapped;
        }
    }

    private static IResult SummaryNotFound(string kind, string id) =>
        TypedResults.Problem(
            title: "Summary not found.",
            detail: $"No stored summary of {kind.ToLowerInvariant()} '{id}' exists yet.",
            statusCode: StatusCodes.Status404NotFound);

    private static IResult DraftNotFound(Guid id) =>
        TypedResults.Problem(
            title: "Draft not found.",
            detail: $"No email draft with id '{id}' exists.",
            statusCode: StatusCodes.Status404NotFound);

    private static IResult DraftNotProposed(string detail) =>
        TypedResults.Problem(
            title: "Draft is not proposed.",
            detail: detail,
            statusCode: StatusCodes.Status409Conflict);
}
