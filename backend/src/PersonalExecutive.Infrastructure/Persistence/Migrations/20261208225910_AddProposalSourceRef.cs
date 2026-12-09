using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalExecutive.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddProposalSourceRef : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "source_ref",
                table: "calendar_event_proposals",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_calendar_event_proposals_source_ref",
                table: "calendar_event_proposals",
                column: "source_ref",
                unique: true,
                filter: "source_ref IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_calendar_event_proposals_source_ref",
                table: "calendar_event_proposals");

            migrationBuilder.DropColumn(
                name: "source_ref",
                table: "calendar_event_proposals");
        }
    }
}
