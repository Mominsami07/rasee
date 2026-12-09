using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonalExecutive.Domain.Tasks;

namespace PersonalExecutive.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>categories</c>: snake_case columns like <c>audit_log_entries</c>. Name uniqueness is
/// case-insensitive, enforced by a functional unique index on <c>lower(name)</c> that EF Core
/// cannot express in the model, so it is created with raw SQL in the <c>AddTasksAndCategories</c>
/// migration (index <see cref="NameUniqueIndex"/>).
/// </summary>
public sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    /// <summary>Name of the unique index on <c>lower(name)</c> created by the migration.</summary>
    public const string NameUniqueIndex = "ux_categories_name_lower";

    public void Configure(EntityTypeBuilder<Category> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("categories");

        builder.HasKey(category => category.Id);

        builder.Property(category => category.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(category => category.Name)
            .HasColumnName("name")
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(category => category.Color)
            .HasColumnName("color")
            .HasMaxLength(7);

        builder.Property(category => category.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();
    }
}
