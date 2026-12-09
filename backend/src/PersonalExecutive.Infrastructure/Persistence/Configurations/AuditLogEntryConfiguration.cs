using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PersonalExecutive.Infrastructure.Persistence.Configurations;

public sealed class AuditLogEntryConfiguration : IEntityTypeConfiguration<AuditLogEntry>
{
    public void Configure(EntityTypeBuilder<AuditLogEntry> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("audit_log_entries");

        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(entry => entry.OccurredAtUtc)
            .HasColumnName("occurred_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(entry => entry.Actor)
            .HasColumnName("actor")
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(entry => entry.Action)
            .HasColumnName("action")
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(entry => entry.Target)
            .HasColumnName("target")
            .HasMaxLength(500);

        builder.Property(entry => entry.Outcome)
            .HasColumnName("outcome")
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(entry => entry.Details)
            .HasColumnName("details")
            .HasColumnType("jsonb");
    }
}
