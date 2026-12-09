using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalExecutive.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCalendarProposals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "calendar_event_proposals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    summary = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "text", nullable: true),
                    location = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    start = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    end = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    time_zone = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    google_event_id = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    html_link = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    error_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_calendar_event_proposals", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_calendar_event_proposals_status",
                table: "calendar_event_proposals",
                column: "status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "calendar_event_proposals");
        }
    }
}
