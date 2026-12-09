using PersonalExecutive.Api.Modules;
using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Domain.Calendar;

namespace PersonalExecutive.Api.Modules.Calendar;

/// <summary>
/// The approval-gated event proposals of <c>/api/calendar</c> (D-012, the same pattern as the email
/// drafts of D-011). Creating or editing a proposal only stores it; <c>POST .../{id}/approve</c>
/// is the single request that may create the event in Google Calendar, and it creates it once.
/// </summary>
public static class CalendarProposalEndpoints
{
    public static RouteGroupBuilder MapCalendarProposalEndpoints(this RouteGroupBuilder group)
    {
        ArgumentNullException.ThrowIfNull(group);

        group.MapPost("/proposals", CreateAsync)
            .WithName("CreateCalendarProposal")
            .WithSummary("Stores a proposed event; nothing is created in Google Calendar yet.")
            .Produces<CalendarProposalResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem();

        group.MapGet("/proposals", ListAsync)
            .WithName("ListCalendarProposals")
            .WithSummary("Lists the local proposals, newest first, optionally filtered by status.")
            .Produces<IReadOnlyList<CalendarProposalResponse>>()
            .ProducesValidationProblem();

        group.MapGet("/proposals/{id:guid}", GetAsync)
            .WithName("GetCalendarProposal")
            .Produces<CalendarProposalResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/proposals/{id:guid}", UpdateAsync)
            .WithName("UpdateCalendarProposal")
            .WithSummary("Edits a proposed event (summary, description, location, start, end); every field error at once.")
            .Produces<CalendarProposalResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/proposals/{id:guid}/approve", ApproveAsync)
            .WithName("ApproveCalendarProposal")
            .WithSummary("Creates the event in Google Calendar exactly once (no invitations are sent).")
            .Produces<CalendarProposalDecisionResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/proposals/{id:guid}/reject", RejectAsync)
            .WithName("RejectCalendarProposal")
            .WithSummary("Rejects a proposed event: nothing is created.")
            .Produces<CalendarProposalDecisionResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return group;
    }

    private static async Task<IResult> CreateAsync(
        HttpRequest request,
        ICalendarProposalService proposals,
        CancellationToken cancellationToken)
    {
        var body = await JsonBodyReader.ReadAsync<CalendarProposalRequest>(request, cancellationToken);
        var created = await proposals.CreateAsync(body.Value ?? new CalendarProposalRequest(), cancellationToken, body.Errors);
        return TypedResults.Created($"/api/calendar/proposals/{created.Id}", created);
    }

    private static async Task<IResult> ListAsync(
        string? status,
        ICalendarProposalService proposals,
        CancellationToken cancellationToken)
    {
        var parsed = CalendarQueryValidator.ParseStatus(status);
        return await CalendarProblemMapping.WithCalendarErrors(async () =>
            TypedResults.Ok(await proposals.ListAsync(parsed, cancellationToken)));
    }

    private static async Task<IResult> GetAsync(
        Guid id,
        ICalendarProposalService proposals,
        CancellationToken cancellationToken)
    {
        var proposal = await proposals.GetAsync(id, cancellationToken);
        return proposal is null ? NotFound(id) : TypedResults.Ok(proposal);
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        HttpRequest request,
        ICalendarProposalService proposals,
        CancellationToken cancellationToken)
    {
        var body = await JsonBodyReader.ReadAsync<CalendarProposalRequest>(request, cancellationToken);

        try
        {
            var updated = await proposals.UpdateAsync(id, body.Value ?? new CalendarProposalRequest(), cancellationToken, body.Errors);
            return updated is null ? NotFound(id) : TypedResults.Ok(updated);
        }
        catch (CalendarProposalNotProposedException exception)
        {
            return NotProposed(exception.Message);
        }
    }

    private static async Task<IResult> ApproveAsync(
        Guid id,
        ICalendarProposalService proposals,
        CancellationToken cancellationToken) =>
        DecisionResult(await proposals.ApproveAsync(id, cancellationToken), id);

    private static async Task<IResult> RejectAsync(
        Guid id,
        ICalendarProposalService proposals,
        CancellationToken cancellationToken) =>
        DecisionResult(await proposals.RejectAsync(id, cancellationToken), id);

    private static IResult DecisionResult(CalendarProposalDecisionResult result, Guid id) =>
        result.Response is { } response
            ? TypedResults.Ok(response)
            : result.Failure == CalendarProposalFailure.NotFound
                ? NotFound(id)
                : NotProposed("The proposal was already approved or rejected; it cannot be decided again.");

    private static IResult NotFound(Guid id) =>
        TypedResults.Problem(
            title: "Proposal not found.",
            detail: $"No calendar proposal with id '{id}' exists.",
            statusCode: StatusCodes.Status404NotFound);

    private static IResult NotProposed(string detail) =>
        TypedResults.Problem(
            title: "Proposal is not proposed.",
            detail: detail,
            statusCode: StatusCodes.Status409Conflict);
}
