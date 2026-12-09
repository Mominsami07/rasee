using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonalExecutive.Domain.Calendar;

namespace PersonalExecutive.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>calendar_event_proposals</c>: a proposed event and its approval state. The status is stored
/// as a string (readable, and the target of the conditional update of an approval); the
/// description is the only long text. The Google id and link stay null until Google confirmed the
/// event.
/// </summary>
public sealed class CalendarEventProposalConfiguration : IEntityTypeConfiguration<CalendarEventProposal>
{
    /// <summary>The unique filtered index on <c>source_ref</c> (one proposal per plan block).</summary>
    public const string SourceRefUniqueIndex = "ux_calendar_event_proposals_source_ref";

    public void Configure(EntityTypeBuilder<CalendarEventProposal> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("calendar_event_proposals");

        builder.HasKey(proposal => proposal.Id);

        builder.Property(proposal => proposal.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(proposal => proposal.Summary)
            .HasColumnName("summary")
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(proposal => proposal.Description)
            .HasColumnName("description")
            .HasColumnType("text");

        builder.Property(proposal => proposal.Location)
            .HasColumnName("location")
            .HasMaxLength(300);

        builder.Property(proposal => proposal.Start)
            .HasColumnName("start")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(proposal => proposal.End)
            .HasColumnName("end")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(proposal => proposal.TimeZone)
            .HasColumnName("time_zone")
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(proposal => proposal.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(proposal => proposal.GoogleEventId)
            .HasColumnName("google_event_id")
            .HasMaxLength(1024);

        builder.Property(proposal => proposal.HtmlLink)
            .HasColumnName("html_link")
            .HasMaxLength(2048);

        builder.Property(proposal => proposal.ErrorCode)
            .HasColumnName("error_code")
            .HasMaxLength(100);

        builder.Property(proposal => proposal.Source)
            .HasColumnName("source")
            .HasMaxLength(20)
            .IsRequired();

        // What the proposal was made from (a plan block), null for a plain proposal. The unique
        // index is filtered to the non-null values: a block can have at most one proposal, and
        // any number of proposals may have no source ref (D-016).
        builder.Property(proposal => proposal.SourceRef)
            .HasColumnName("source_ref")
            .HasMaxLength(CalendarEventProposal.SourceRefMaxLength);

        builder.HasIndex(proposal => proposal.SourceRef)
            .HasDatabaseName(SourceRefUniqueIndex)
            .IsUnique()
            .HasFilter("source_ref IS NOT NULL");

        builder.Property(proposal => proposal.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(proposal => proposal.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.HasIndex(proposal => proposal.Status)
            .HasDatabaseName("ix_calendar_event_proposals_status");

        // Derived from the id: never a column.
        builder.Ignore(proposal => proposal.GoogleEventIdForInsert);
    }
}
