using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonalExecutive.Domain.Tasks;

namespace PersonalExecutive.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>tasks</c>: snake_case columns like <c>audit_log_entries</c>. Enums are stored as strings
/// (readable in the database); logical ordering is applied when sorting, not by the stored text.
/// The FK to <c>categories</c> is <c>ON DELETE SET NULL</c>, so deleting a category leaves its
/// tasks uncategorized.
/// </summary>
public sealed class TaskItemConfiguration : IEntityTypeConfiguration<TaskItem>
{
    public void Configure(EntityTypeBuilder<TaskItem> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("tasks");

        builder.HasKey(task => task.Id);

        builder.Property(task => task.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(task => task.Title)
            .HasColumnName("title")
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(task => task.Description)
            .HasColumnName("description")
            .HasMaxLength(4000);

        builder.Property(task => task.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(task => task.Priority)
            .HasColumnName("priority")
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(task => task.DueDate)
            .HasColumnName("due_date")
            .HasColumnType("date");

        builder.Property(task => task.CategoryId)
            .HasColumnName("category_id");

        builder.Property(task => task.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(task => task.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(task => task.CompletedAtUtc)
            .HasColumnName("completed_at_utc")
            .HasColumnType("timestamptz");

        builder.HasOne(task => task.Category)
            .WithMany(category => category.Tasks)
            .HasForeignKey(task => task.CategoryId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(task => task.Status)
            .HasDatabaseName("ix_tasks_status");

        builder.HasIndex(task => task.DueDate)
            .HasDatabaseName("ix_tasks_due_date");

        builder.HasIndex(task => task.CategoryId)
            .HasDatabaseName("ix_tasks_category_id");
    }
}
