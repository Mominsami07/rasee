using Microsoft.EntityFrameworkCore;
using PersonalExecutive.Domain.Assistant;
using PersonalExecutive.Domain.Calendar;
using PersonalExecutive.Domain.Dashboard;
using PersonalExecutive.Domain.Gmail;
using PersonalExecutive.Domain.Google;
using PersonalExecutive.Domain.Memory;
using PersonalExecutive.Domain.Tasks;

namespace PersonalExecutive.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<AuditLogEntry> AuditLogEntries => Set<AuditLogEntry>();

    public DbSet<TaskItem> Tasks => Set<TaskItem>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<Conversation> Conversations => Set<Conversation>();

    public DbSet<ConversationMessage> ConversationMessages => Set<ConversationMessage>();

    public DbSet<AssistantAction> AssistantActions => Set<AssistantAction>();

    public DbSet<GoogleConnection> GoogleConnections => Set<GoogleConnection>();

    public DbSet<OAuthState> OAuthStates => Set<OAuthState>();

    public DbSet<EmailSummary> EmailSummaries => Set<EmailSummary>();

    public DbSet<EmailDraft> EmailDrafts => Set<EmailDraft>();

    public DbSet<CalendarEventProposal> CalendarEventProposals => Set<CalendarEventProposal>();

    public DbSet<DailyPlan> DailyPlans => Set<DailyPlan>();

    public DbSet<PlanSuggestion> PlanSuggestions => Set<PlanSuggestion>();

    public DbSet<MemoryItem> MemoryItems => Set<MemoryItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
