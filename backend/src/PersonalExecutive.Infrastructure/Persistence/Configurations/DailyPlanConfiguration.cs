using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonalExecutive.Application.Dashboard;
using PersonalExecutive.Domain.Dashboard;

namespace PersonalExecutive.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>daily_plans</c>: one AI plan per date. The summary is short text; the blocks and the
/// assumptions are the model's JSON output stored as text (the database never queries inside
/// them), and the dropped count is a plain number.
/// </summary>
public sealed class DailyPlanConfiguration : IEntityTypeConfiguration<DailyPlan>
{
    public void Configure(EntityTypeBuilder<DailyPlan> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("daily_plans");

        builder.HasKey(plan => plan.Id);

        builder.Property(plan => plan.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(plan => plan.Date)
            .HasColumnName("date")
            .HasColumnType("date")
            .IsRequired();

        builder.Property(plan => plan.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(plan => plan.Model)
            .HasColumnName("model")
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(plan => plan.Summary)
            .HasColumnName("summary")
            .HasMaxLength(DailyPlanLimits.SummaryMaxLength)
            .IsRequired();

        builder.Property(plan => plan.BlocksJson)
            .HasColumnName("blocks_json")
            .HasColumnType("text")
            .IsRequired();

        builder.Property(plan => plan.AssumptionsJson)
            .HasColumnName("assumptions_json")
            .HasColumnType("text")
            .IsRequired();

        builder.Property(plan => plan.DroppedCount)
            .HasColumnName("dropped_count")
            .IsRequired();

        // The latest plan of a date is one query: date, newest first.
        builder.HasIndex(plan => new { plan.Date, plan.CreatedAtUtc })
            .HasDatabaseName("ix_daily_plans_date_created_at_utc");

        // The suggestions are loaded with their plan, through the Plan navigation.
        builder.HasMany(plan => plan.Suggestions)
            .WithOne(suggestion => suggestion.Plan)
            .HasForeignKey(suggestion => suggestion.PlanId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
