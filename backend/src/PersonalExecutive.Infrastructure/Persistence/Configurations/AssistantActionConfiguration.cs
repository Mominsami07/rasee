using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonalExecutive.Domain.Assistant;

namespace PersonalExecutive.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>assistant_actions</c>: one row per tool call of the model. Enums are stored as strings
/// (readable in the database), the arguments/result/errors are <c>jsonb</c>, and the FK to the
/// conversation cascades (deleting a conversation deletes its actions).
/// </summary>
public sealed class AssistantActionConfiguration : IEntityTypeConfiguration<AssistantAction>
{
    public void Configure(EntityTypeBuilder<AssistantAction> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("assistant_actions");

        builder.HasKey(action => action.Id);

        builder.Property(action => action.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(action => action.ConversationId)
            .HasColumnName("conversation_id")
            .IsRequired();

        builder.Property(action => action.MessageId)
            .HasColumnName("message_id")
            .IsRequired();

        builder.Property(action => action.ToolCallId)
            .HasColumnName("tool_call_id")
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(action => action.ToolName)
            .HasColumnName("tool_name")
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(action => action.Arguments)
            .HasColumnName("arguments")
            .HasColumnType("jsonb");

        builder.Property(action => action.Risk)
            .HasColumnName("risk")
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(action => action.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(action => action.Result)
            .HasColumnName("result")
            .HasColumnType("jsonb");

        builder.Property(action => action.Errors)
            .HasColumnName("errors")
            .HasColumnType("jsonb");

        builder.Property(action => action.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(action => action.DecidedAtUtc)
            .HasColumnName("decided_at_utc")
            .HasColumnType("timestamptz");

        // The conversation owns its actions; the message is referenced by id only (it is deleted
        // with the same conversation anyway, so a second cascade path would only confuse EF).
        builder.HasOne(action => action.Conversation)
            .WithMany(conversation => conversation.Actions)
            .HasForeignKey(action => action.ConversationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(action => new { action.ConversationId, action.CreatedAtUtc })
            .HasDatabaseName("ix_assistant_actions_conversation_id_created_at_utc");

        builder.HasIndex(action => action.Status)
            .HasDatabaseName("ix_assistant_actions_status");

        builder.HasIndex(action => action.MessageId)
            .HasDatabaseName("ix_assistant_actions_message_id");
    }
}
