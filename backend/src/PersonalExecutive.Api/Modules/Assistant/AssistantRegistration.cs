using PersonalExecutive.Application.Assistant;
using PersonalExecutive.Application.Assistant.Tools;
using PersonalExecutive.Infrastructure.Assistant;

namespace PersonalExecutive.Api.Modules.Assistant;

/// <summary>
/// Registers the assistant services: the SubQ provider as a typed <see cref="HttpClient"/> (no
/// global timeout, each attempt is bounded by <c>Ai:RequestTimeoutSeconds</c> inside the
/// provider), the context builder, the tools and their registry, the tool execution service, the
/// approval service and the conversation service.
/// </summary>
public static class AssistantRegistration
{
    public static IServiceCollection AddAssistantModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddHttpClient(SubqAiProvider.HttpClientName, client => client.Timeout = Timeout.InfiniteTimeSpan);
        services.AddScoped<IAiProvider>(serviceProvider => new SubqAiProvider(
            serviceProvider.GetRequiredService<IHttpClientFactory>().CreateClient(SubqAiProvider.HttpClientName),
            serviceProvider.GetRequiredService<AiOptions>(),
            serviceProvider.GetRequiredService<ILogger<SubqAiProvider>>(),
            serviceProvider.GetRequiredService<TimeProvider>()));

        // Tools reuse the Tasks services and validators (registered by Program). They are SCOPED:
        // a tool uses ITaskService -> AppDbContext, so it must never be captured by a singleton.
        services.AddScoped<IAssistantTool, ListTasksTool>();
        services.AddScoped<IAssistantTool, GetTaskTool>();
        services.AddScoped<IAssistantTool, ListCategoriesTool>();
        services.AddScoped<IAssistantTool, CreateTaskTool>();
        services.AddScoped<IAssistantTool, UpdateTaskTool>();
        services.AddScoped<IAssistantTool, SetTaskStatusTool>();
        services.AddScoped<IAssistantTool, DeleteTaskTool>();

        // The calendar tools reuse the Calendar services (ICalendarClient, IGoogleConnectionRepository,
        // CalendarOptions, the approval-gated ICalendarProposalService), so they are SCOPED too.
        // get_busy_times returns times only; propose_calendar_event only stores a proposal.
        services.AddScoped<IAssistantTool, GetBusyTimesTool>();
        services.AddScoped<IAssistantTool, ProposeCalendarEventTool>();

        // Saves a note about the user (D-015): approval required, reusing the Memory service.
        services.AddScoped<IAssistantTool, RememberTool>();

        // The catalogue holds DEFINITIONS only (name, description, schema, risk): no dependencies,
        // so a singleton is safe and its constructor (unique names, strict schemas) runs once.
        // AssistantToolsStartupCheck runs it at startup, not lazily on the first request.
        services.AddSingleton(serviceProvider => new AssistantToolCatalog(AssistantToolDefinitions.All));

        // The registry is scoped: it resolves the executable tool by name inside the request.
        services.AddScoped<ToolRegistry>();

        services.AddSingleton<ContextBuilder>();
        services.AddScoped<ToolExecutionService>();
        services.AddScoped<IApprovalService, ApprovalService>();
        services.AddScoped<IConversationService, ConversationService>();

        return services;
    }
}
