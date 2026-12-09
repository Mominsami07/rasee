using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonalExecutive.Domain.Gmail;

namespace PersonalExecutive.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>email_drafts</c>: a reply draft and its approval state. The status is stored as a string
/// (readable in the database and the target of the conditional update of an approval); the body is
/// the only long text.
/// </summary>
public sealed class EmailDraftConfiguration : IEntityTypeConfiguration<EmailDraft>
{
    public void Configure(EntityTypeBuilder<EmailDraft> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("email_drafts");

        builder.HasKey(draft => draft.Id);

        builder.Property(draft => draft.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(draft => draft.ThreadId)
            .HasColumnName("thread_id")
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(draft => draft.InReplyToMessageId)
            .HasColumnName("in_reply_to_message_id")
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(draft => draft.InReplyToMessageIdHeader)
            .HasColumnName("in_reply_to_message_id_header")
            .HasMaxLength(500);

        builder.Property(draft => draft.To)
            .HasColumnName("to_address")
            .HasMaxLength(320)
            .IsRequired();

        builder.Property(draft => draft.Subject)
            .HasColumnName("subject")
            .HasMaxLength(250)
            .IsRequired();

        builder.Property(draft => draft.Body)
            .HasColumnName("body")
            .HasColumnType("text")
            .IsRequired();

        builder.Property(draft => draft.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(draft => draft.GmailDraftId)
            .HasColumnName("gmail_draft_id")
            .HasMaxLength(200);

        builder.Property(draft => draft.ErrorCode)
            .HasColumnName("error_code")
            .HasMaxLength(100);

        builder.Property(draft => draft.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(draft => draft.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.HasIndex(draft => draft.Status)
            .HasDatabaseName("ix_email_drafts_status");
    }
}
