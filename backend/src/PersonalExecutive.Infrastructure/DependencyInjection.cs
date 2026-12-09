using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PersonalExecutive.Application.Assistant;
using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Dashboard;
using PersonalExecutive.Application.Gmail;
using PersonalExecutive.Application.Google;
using PersonalExecutive.Application.Memory;
using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Infrastructure.Persistence;
using PersonalExecutive.Infrastructure.Persistence.Repositories;

namespace PersonalExecutive.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddDbContext<AppDbContext>((serviceProvider, options) =>
        {
            var configuration = serviceProvider.GetRequiredService<IConfiguration>();
            var connectionString = configuration.GetConnectionString("Default");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    "Missing required configuration 'ConnectionStrings:Default'. " +
                    "Set it with 'dotnet user-secrets set \"ConnectionStrings:Default\" \"...\"' " +
                    "or the 'ConnectionStrings__Default' environment variable.");
            }

            options.UseNpgsql(connectionString);
        });

        services.AddSingleton(TimeProvider.System);
        services.AddScoped<ITaskRepository, TaskRepository>();
        services.AddScoped<ICategoryRepository, CategoryRepository>();
        services.AddScoped<IConversationRepository, ConversationRepository>();
        services.AddScoped<IAssistantActionRepository, AssistantActionRepository>();
        services.AddScoped<IAuditLog, AuditLog>();
        services.AddScoped<IGoogleConnectionRepository, GoogleConnectionRepository>();
        services.AddScoped<IOAuthStateRepository, OAuthStateRepository>();
        services.AddScoped<IEmailSummaryRepository, EmailSummaryRepository>();
        services.AddScoped<IEmailDraftRepository, EmailDraftRepository>();
        services.AddScoped<ICalendarProposalRepository, CalendarProposalRepository>();
        services.AddScoped<IDailyPlanRepository, DailyPlanRepository>();
        services.AddScoped<IMemoryRepository, MemoryRepository>();

        return services;
    }
}
