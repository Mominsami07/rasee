using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonalExecutive.Domain.Assistant;

namespace PersonalExecutive.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>conversation_messages</c>: ordered by <c>sequence</c> per conversation, enforced by a unique
/// index on (conversation_id, sequence). <c>tool_calls</c> is <c>jsonb</c> (assistant messages) and
/// <c>tool_call_id</c> belongs to tool messages, so the history rebuilds as valid pairs. The FK
/// cascades: deleting a conversation deletes its messages.
/// </summary>
public sealed class ConversationMessageConfiguration : IEntityTypeConfiguration<ConversationMessage>
{
    public void Configure(EntityTypeBuilder<ConversationMessage> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("conversation_messages");

        builder.HasKey(message => message.Id);

        builder.Property(message => message.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(message => message.ConversationId)
            .HasColumnName("conversation_id")
            .IsRequired();

        builder.Property(message => message.Sequence)
            .HasColumnName("sequence")
            .IsRequired();

        builder.Property(message => message.Role)
            .HasColumnName("role")
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(message => message.Content)
            .HasColumnName("content")
            .HasColumnType("text");

        builder.Property(message => message.ToolCalls)
            .HasColumnName("tool_calls")
            .HasColumnType("jsonb");

        builder.Property(message => message.ToolCallId)
            .HasColumnName("tool_call_id")
            .HasMaxLength(200);

        builder.Property(message => message.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.HasIndex(message => new { message.ConversationId, message.Sequence })
            .IsUnique()
            .HasDatabaseName("ux_conversation_messages_conversation_id_sequence");
    }
}
