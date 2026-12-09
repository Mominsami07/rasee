using PersonalExecutive.Application.Dashboard;

namespace PersonalExecutive.Api.Modules.Dashboard;

/// <summary>
/// Registers the Dashboard module (D-014, daily planning): the briefing and summary facts, then
/// the AI daily plan (one tool-less call) and the approval of its suggestions. The routes are
/// mapped by <see cref="MapDashboardModule"/>.
/// </summary>
public static class DashboardModule
{
    public static IServiceCollection AddDashboardModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // The task facts are read over the whole task list and the calendar over the day window.
        services.AddScoped<IDashboardService, DashboardService>();

        // The AI plan: the tool-less call, the strict parser and the stored suggestions (D-014).
        services.AddScoped<DailyPlanAiService>();
        services.AddScoped<IDailyPlanService, DailyPlanService>();
        services.AddScoped<IPlanSuggestionService, PlanSuggestionService>();

        // A plan block becomes a calendar proposal (D-016): the existing proposal service does the
        // validation, the conflict check and the storing; nothing here reaches Google.
        services.AddScoped<IPlanBlockProposalService, PlanBlockProposalService>();

        return services;
    }

    /// <summary>Maps the <c>/api/dashboard</c> route group.</summary>
    public static IEndpointRouteBuilder MapDashboardModule(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGroup("/api/dashboard")
            .WithTags("Dashboard")
            .MapDashboardEndpoints()
            .MapDailyPlanEndpoints();
        return endpoints;
    }
}
