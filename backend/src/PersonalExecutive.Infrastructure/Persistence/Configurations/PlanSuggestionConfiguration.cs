using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonalExecutive.Application.Dashboard;
using PersonalExecutive.Domain.Dashboard;

namespace PersonalExecutive.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>plan_suggestions</c>: one proposed task change and its approval state. The kind, the value
/// and the status are stored as strings (readable, and the status is the target of the
/// conditional update of an approval); the reason is the model's short text.
/// </summary>
public sealed class PlanSuggestionConfiguration : IEntityTypeConfiguration<PlanSuggestion>
{
    public void Configure(EntityTypeBuilder<PlanSuggestion> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("plan_suggestions");

        builder.HasKey(suggestion => suggestion.Id);

        builder.Property(suggestion => suggestion.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(suggestion => suggestion.PlanId)
            .HasColumnName("plan_id")
            .IsRequired();

        builder.Property(suggestion => suggestion.Kind)
            .HasColumnName("kind")
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(suggestion => suggestion.TaskId)
            .HasColumnName("task_id")
            .IsRequired();

        builder.Property(suggestion => suggestion.Value)
            .HasColumnName("value")
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(suggestion => suggestion.Reason)
            .HasColumnName("reason")
            .HasMaxLength(DailyPlanLimits.ReasonMaxLength)
            .IsRequired();

        builder.Property(suggestion => suggestion.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(suggestion => suggestion.ErrorCode)
            .HasColumnName("error_code")
            .HasMaxLength(100);

        builder.Property(suggestion => suggestion.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(suggestion => suggestion.DecidedAtUtc)
            .HasColumnName("decided_at_utc")
            .HasColumnType("timestamptz");

        // The open suggestions of a date are found through the plan: status and plan together.
        builder.HasIndex(suggestion => new { suggestion.Status, suggestion.PlanId })
            .HasDatabaseName("ix_plan_suggestions_status_plan_id");

        // The referenced task is not a navigation (a suggestion never loads it): a plain column,
        // indexed for the approve path. A deleted task leaves a stale id, which the approve path
        // reports honestly as task_not_found.
        builder.HasIndex(suggestion => suggestion.TaskId)
            .HasDatabaseName("ix_plan_suggestions_task_id");
    }
}
