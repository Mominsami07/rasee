using PersonalExecutive.Api.Modules;
using PersonalExecutive.Api.Modules.Assistant;
using PersonalExecutive.Application.Assistant;
using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Dashboard;

namespace PersonalExecutive.Api.Modules.Dashboard;

/// <summary>
/// The AI planning endpoints of <c>/api/dashboard</c> (D-014): one plan with one tool-less model
/// call, its two reads, and the approve/reject of its suggestions. Endpoints translate HTTP to
/// application calls; validation is in the Application layer (all field errors at once) and the
/// provider failures are mapped like the assistant's (503/502, never 500).
/// </summary>
public static class DailyPlanEndpoints
{
    public static RouteGroupBuilder MapDailyPlanEndpoints(this RouteGroupBuilder group)
    {
        ArgumentNullException.ThrowIfNull(group);

        group.MapPost("/plans", CreateAsync)
            .WithName("CreateDailyPlan")
            .WithSummary("Builds one daily plan with one AI call without tools, stores it with its suggested task changes (proposed) and returns the briefing facts it was built from.")
            .Produces<DailyPlanResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapGet("/plans/latest", GetLatestAsync)
            .WithName("GetLatestDailyPlan")
            .WithSummary("The newest stored daily plan of a date (default today).")
            .Produces<DailyPlanResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/plans/{id:guid}", GetAsync)
            .WithName("GetDailyPlan")
            .WithSummary("One stored daily plan by id.")
            .Produces<DailyPlanResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/suggestions/{id:guid}/approve", ApproveAsync)
            .WithName("ApprovePlanSuggestion")
            .WithSummary("Applies one proposed task change exactly once through the task service.")
            .Produces<PlanSuggestionDecisionResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/suggestions/{id:guid}/reject", RejectAsync)
            .WithName("RejectPlanSuggestion")
            .WithSummary("Rejects one proposed task change: nothing changes in the tasks.")
            .Produces<PlanSuggestionDecisionResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/plans/{planId:guid}/blocks/{index:int}/proposal", CreateBlockProposalAsync)
            .WithName("CreatePlanBlockProposal")
            .WithSummary("Stores a calendar event proposal for one time block of a daily plan (0-based index). Nothing is created in Google Calendar: it is reviewed and approved on the Calendar proposals page.")
            .Produces<CalendarProposalResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return group;
    }

    private static async Task<IResult> CreateAsync(
        HttpRequest request,
        IDailyPlanService plans,
        CancellationToken cancellationToken)
    {
        var body = await JsonBodyReader.ReadAsync<CreateDailyPlanRequest>(request, cancellationToken);

        try
        {
            var created = await plans.GenerateAsync(body.Value ?? new CreateDailyPlanRequest(), cancellationToken, body.Errors);
            return TypedResults.Created($"/api/dashboard/plans/{created.Id}", created);
        }
        catch (AiProviderException exception)
        {
            return AiProviderProblemMapping.ToProblem(exception);
        }
        catch (DailyPlanAnswerException)
        {
            return TypedResults.Problem(
                title: DailyPlanAnswerException.SafeMessage,
                detail: "The AI returned an answer this app could not read. Nothing was stored; try again.",
                statusCode: StatusCodes.Status502BadGateway);
        }
    }

    private static async Task<IResult> GetLatestAsync(
        string? date,
        IDailyPlanService plans,
        CalendarOptions calendarOptions,
        IClock clock,
        CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.UtcNow, calendarOptions.ResolveTimeZone()).DateTime);
        var day = DashboardQueryValidator.ParseDate(date, today);

        var plan = await plans.GetLatestAsync(day, cancellationToken);
        return plan is null ? PlanNotFound($"No daily plan for {day:yyyy-MM-dd} exists yet.") : TypedResults.Ok(plan);
    }

    private static async Task<IResult> GetAsync(Guid id, IDailyPlanService plans, CancellationToken cancellationToken)
    {
        var plan = await plans.GetAsync(id, cancellationToken);
        return plan is null ? PlanNotFound($"No daily plan with id '{id}' exists.") : TypedResults.Ok(plan);
    }

    private static async Task<IResult> ApproveAsync(Guid id, IPlanSuggestionService suggestions, CancellationToken cancellationToken) =>
        DecisionResult(await suggestions.ApproveAsync(id, cancellationToken), id);

    private static async Task<IResult> RejectAsync(Guid id, IPlanSuggestionService suggestions, CancellationToken cancellationToken) =>
        DecisionResult(await suggestions.RejectAsync(id, cancellationToken), id);

    private static IResult DecisionResult(PlanSuggestionDecisionResult result, Guid id) =>
        result.Response is { } response
            ? TypedResults.Ok(response)
            : result.Failure == PlanSuggestionFailure.NotFound
                ? SuggestionNotFound(id)
                : SuggestionNotProposed("The suggestion was already decided or superseded; it cannot be decided again.");

    private static IResult PlanNotFound(string detail) =>
        TypedResults.Problem(title: "Daily plan not found.", detail: detail, statusCode: StatusCodes.Status404NotFound);

    private static IResult SuggestionNotFound(Guid id) =>
        TypedResults.Problem(
            title: "Suggestion not found.",
            detail: $"No plan suggestion with id '{id}' exists.",
            statusCode: StatusCodes.Status404NotFound);

    private static IResult SuggestionNotProposed(string detail) =>
        TypedResults.Problem(title: "Suggestion is not proposed.", detail: detail, statusCode: StatusCodes.Status409Conflict);

    private static async Task<IResult> CreateBlockProposalAsync(
        Guid planId,
        int index,
        IPlanBlockProposalService blockProposals,
        CancellationToken cancellationToken)
    {
        var result = await blockProposals.CreateFromBlockAsync(planId, index, cancellationToken);
        if (result.Response is { } response)
        {
            return TypedResults.Created($"/api/calendar/proposals/{response.Id}", response);
        }

        return result.Failure switch
        {
            PlanBlockProposalFailure.PlanSuperseded => CodedProblem(
                DashboardProblemCodes.PlanSuperseded,
                "The daily plan is superseded.",
                "A newer plan exists for this date; its blocks replaced this plan's."),
            PlanBlockProposalFailure.BlockAlreadyProposed => CodedProblem(
                DashboardProblemCodes.BlockAlreadyProposed,
                "The plan block already has a proposal.",
                "This block was already turned into a calendar proposal; review it on the Calendar proposals page.",
                new Dictionary<string, object?> { ["proposalId"] = result.ExistingProposalId }),
            _ => PlanNotFound($"No daily plan with id '{planId}' exists, or it has no block with index {index}."),
        };
    }

    /// <summary>A 409 problem whose stable code travels in <c>type</c> and <c>code</c> (like Calendar's).</summary>
    private static IResult CodedProblem(
        string code,
        string title,
        string detail,
        IReadOnlyDictionary<string, object?>? extra = null)
    {
        var extensions = new Dictionary<string, object?> { ["code"] = code };
        foreach (var (key, value) in extra ?? new Dictionary<string, object?>())
        {
            extensions[key] = value;
        }

        return TypedResults.Problem(
            title: title,
            detail: detail,
            statusCode: StatusCodes.Status409Conflict,
            type: DashboardProblemCodes.TypeOf(code),
            extensions: extensions);
    }
}
