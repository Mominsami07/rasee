using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonalExecutive.Domain.Gmail;

namespace PersonalExecutive.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>email_summaries</c>: one AI summary of a Gmail message or thread. The index on
/// <c>(gmail_id, kind, created_at_utc)</c> serves "the latest summary of this email".
/// </summary>
public sealed class EmailSummaryConfiguration : IEntityTypeConfiguration<EmailSummary>
{
    public void Configure(EntityTypeBuilder<EmailSummary> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("email_summaries");

        builder.HasKey(summary => summary.Id);

        builder.Property(summary => summary.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(summary => summary.GmailId)
            .HasColumnName("gmail_id")
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(summary => summary.Kind)
            .HasColumnName("kind")
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(summary => summary.Text)
            .HasColumnName("text")
            .HasColumnType("text")
            .IsRequired();

        builder.Property(summary => summary.Model)
            .HasColumnName("model")
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(summary => summary.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.HasIndex(summary => new { summary.GmailId, summary.Kind, summary.CreatedAtUtc })
            .HasDatabaseName("ix_email_summaries_gmail_id_kind_created_at_utc");
    }
}
