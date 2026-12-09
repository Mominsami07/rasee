using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PersonalExecutive.Application.Assistant;
using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Dashboard;
using PersonalExecutive.Application.Gmail;
using PersonalExecutive.Application.Google;
using PersonalExecutive.Application.Memory;
using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Infrastructure.Gmail;
using PersonalExecutive.IntegrationTests.Infrastructure;

namespace PersonalExecutive.IntegrationTests;

/// <summary>
/// Builds the REAL host container with scope validation and build-time validation switched on, and
/// resolves the request-scoped services. Needs no database (the connection string is unreachable and
/// never opened). Guards the class of bug where a singleton captures a scoped service (R-S2-02-1):
/// unit tests construct services by hand and cannot see DI lifetime errors.
/// </summary>
public sealed class ContainerValidationTests
{
    // ApiFactory is sealed; strict validation is added on top through WithWebHostBuilder. The
    // derived factory does not dispose its parent, and the parent owns the temp key ring (B-003),
    // so StrictHost disposes both.
    private static StrictHost StrictFactory(Action<IServiceCollection>? extra = null)
    {
        var parent = new ApiFactory(ApiFactory.UnreachableConnectionString);
        var derived = parent.WithWebHostBuilder(builder =>
        {
            builder.UseDefaultServiceProvider(options =>
            {
                options.ValidateScopes = true;
                options.ValidateOnBuild = true;
            });
            if (extra is not null)
            {
                builder.ConfigureServices(extra);
            }
        });
        return new StrictHost(parent, derived);
    }

    private sealed class StrictHost(ApiFactory parent, WebApplicationFactory<Program> derived) : IDisposable
    {
        public IServiceProvider Services => derived.Services;

        public void Dispose()
        {
            derived.Dispose();
            parent.Dispose();
        }
    }

    [Fact]
    public void The_container_builds_with_strict_validation_and_resolves_the_scoped_services()
    {
        using var factory = StrictFactory();

        // Building the host runs ValidateOnBuild and the startup tool check in Program.
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;

        Assert.NotNull(services.GetRequiredService<IConversationService>());
        Assert.NotNull(services.GetRequiredService<IApprovalService>());
        Assert.NotNull(services.GetRequiredService<ToolExecutionService>());
        Assert.NotNull(services.GetRequiredService<ToolRegistry>());
        Assert.NotNull(services.GetRequiredService<ITaskService>());
        var tools = services.GetServices<IAssistantTool>().ToArray();
        Assert.Equal(10, tools.Length);
        Assert.Contains(tools, tool => tool.Name == "get_busy_times");
        Assert.Contains(tools, tool => tool.Name == "propose_calendar_event");
        Assert.Contains(tools, tool => tool.Name == "remember");

        // Memory (D-015): the service over its repository, in the request scope.
        Assert.NotNull(services.GetRequiredService<IMemoryService>());
        Assert.NotNull(services.GetRequiredService<IMemoryRepository>());

        // The Google connection layer, including the singleton refresh coordinator (it must not
        // capture a scoped service).
        Assert.NotNull(services.GetRequiredService<IGoogleConnectionService>());
        Assert.NotNull(services.GetRequiredService<IGoogleTokenService>());
        Assert.NotNull(services.GetRequiredService<IGoogleTokenClient>());
        Assert.NotNull(services.GetRequiredService<ITokenProtector>());
        Assert.NotNull(services.GetRequiredService<GoogleTokenRefreshCoordinator>());
        Assert.NotNull(services.GetRequiredService<IGoogleConnectionRepository>());
        Assert.NotNull(services.GetRequiredService<IOAuthStateRepository>());
    }

    /// <summary>
    /// The Gmail module resolves in <b>fake</b> mode (no client id: the fake client) and in
    /// <b>live</b> mode (a fake client id: the live client over its typed HttpClient), so the
    /// configuration-dependent selection never hides a DI error.
    /// </summary>
    [Fact]
    public void The_gmail_module_resolves_in_fake_and_live_mode()
    {
        using (var fakeFactory = StrictFactory())
        using (var scope = fakeFactory.Services.CreateScope())
        {
            var fakeClient = scope.ServiceProvider.GetRequiredService<IGmailClient>();
            Assert.IsType<FakeGmailClient>(fakeClient);
            Assert.Equal("fake", fakeClient.Mode);
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<IGmailService>());

            // The email AI (no tools) and the approval-gated drafts.
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<EmailAiService>());
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<IEmailAiAppService>());
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<IActionItemService>());
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<IEmailDraftService>());
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<IEmailSummaryRepository>());
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<IEmailDraftRepository>());
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<GmailAiOptions>());

            // Calendar: the fake client, the read service and the approval-gated proposals.
            var fakeCalendar = scope.ServiceProvider.GetRequiredService<ICalendarClient>();
            Assert.IsType<PersonalExecutive.Infrastructure.Calendar.FakeCalendarClient>(fakeCalendar);
            Assert.Equal("fake", fakeCalendar.Mode);
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<ICalendarService>());
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<ICalendarProposalService>());
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<ICalendarProposalRepository>());
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<CalendarOptions>());

            // Dashboard (D-014): the briefing/summary facts over the task list and the calendar.
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<IDashboardService>());
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<DashboardOptions>());

            // The AI daily plan: the tool-less call, the plan service and the suggestion approval.
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<DailyPlanAiService>());
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<IDailyPlanService>());
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<IPlanSuggestionService>());
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<IDailyPlanRepository>());

            // A plan block becomes a calendar proposal (D-016), over the proposal service.
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<IPlanBlockProposalService>());

            // Memory resolves in fake mode too (it does not depend on Google).
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<IMemoryService>());
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<IMemoryRepository>());
        }

        using (var liveFactory = StrictFactory(services =>
                   services.AddSingleton(new GoogleOptions { ClientId = "test-client-id.apps.googleusercontent.com" })))
        using (var scope = liveFactory.Services.CreateScope())
        {
            var liveClient = scope.ServiceProvider.GetRequiredService<IGmailClient>();
            Assert.IsType<GmailClient>(liveClient);
            Assert.Equal("live", liveClient.Mode);
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<IGmailService>());

            // The live Calendar client resolves over its named HttpClient too.
            var liveCalendar = scope.ServiceProvider.GetRequiredService<ICalendarClient>();
            Assert.IsType<PersonalExecutive.Infrastructure.Calendar.CalendarClient>(liveCalendar);
            Assert.Equal("live", liveCalendar.Mode);
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<ICalendarService>());
            Assert.Equal(10, scope.ServiceProvider.GetServices<IAssistantTool>().Count());

            // The Dashboard services resolve in live mode too (the calendar client is live there).
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<IDashboardService>());
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<DashboardOptions>());
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<DailyPlanAiService>());
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<IDailyPlanService>());
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<IPlanSuggestionService>());
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<IDailyPlanRepository>());
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<IPlanBlockProposalService>());

            // Memory resolves in live mode too.
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<IMemoryService>());
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<IMemoryRepository>());
        }
    }

    [Fact]
    public void A_singleton_that_captures_a_scoped_service_is_rejected_by_this_container()
    {
        // Proves the guard above would catch the original bug: a singleton built from scoped tools.
        using var factory = StrictFactory(services =>
            services.AddSingleton(provider => provider.GetServices<IAssistantTool>().ToArray()));

        // A factory registration is opaque to ValidateOnBuild; resolving the singleton is what fails,
        // exactly as the first request did in the original bug.
        var error = Assert.ThrowsAny<Exception>(() => factory.Services.GetRequiredService<IAssistantTool[]>());
        Assert.Contains("scoped", error.ToString(), StringComparison.OrdinalIgnoreCase);
    }
}
