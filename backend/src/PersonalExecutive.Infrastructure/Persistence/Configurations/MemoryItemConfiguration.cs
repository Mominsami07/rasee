using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonalExecutive.Domain.Memory;

namespace PersonalExecutive.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>memory_items</c>: the saved notes of the single user (D-015). The text is the only long
/// string; the category and the source are stored as their camelCase wire names (readable in the
/// database) and the timestamps as <c>timestamptz</c>.
/// <para>
/// Duplicate detection is case-insensitive and trimmed, which EF Core cannot express as an index
/// in the model: the migration creates the functional unique index
/// <see cref="TextUniqueIndex"/> on <c>lower(trim(text))</c> with raw SQL, and the repository turns
/// its violation into a duplicate answer instead of a 500.
/// </para>
/// </summary>
public sealed class MemoryItemConfiguration : IEntityTypeConfiguration<MemoryItem>
{
    /// <summary>Name of the unique index on <c>lower(trim(text))</c> created by the migration.</summary>
    public const string TextUniqueIndex = "ux_memory_items_text_normalized";

    public void Configure(EntityTypeBuilder<MemoryItem> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("memory_items");

        builder.HasKey(item => item.Id);

        builder.Property(item => item.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(item => item.Text)
            .HasColumnName("text")
            .HasMaxLength(MemoryItem.TextMaxLength)
            .IsRequired();

        builder.Property(item => item.Category)
            .HasColumnName("category")
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(item => item.Source)
            .HasColumnName("source")
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(item => item.Pinned)
            .HasColumnName("pinned")
            .IsRequired();

        builder.Property(item => item.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(item => item.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();

        // The list order: pinned first, then newest. One index serves both reads and the cap count.
        builder.HasIndex(item => new { item.Pinned, item.UpdatedAtUtc })
            .HasDatabaseName("ix_memory_items_pinned_updated_at_utc");

        builder.HasIndex(item => item.Category)
            .HasDatabaseName("ix_memory_items_category");
    }
}
