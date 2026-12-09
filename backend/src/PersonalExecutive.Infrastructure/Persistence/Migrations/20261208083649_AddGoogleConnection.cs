using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalExecutive.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddGoogleConnection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "google_connections",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: true),
                    granted_scopes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    encrypted_refresh_token = table.Column<string>(type: "text", nullable: false),
                    encrypted_access_token = table.Column<string>(type: "text", nullable: true),
                    access_token_expires_at_utc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    connected_at_utc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    last_error_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_google_connections", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "oauth_states",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    state = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    encrypted_code_verifier = table.Column<string>(type: "text", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    expires_at_utc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    used = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_oauth_states", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_oauth_states_expires_at_utc",
                table: "oauth_states",
                column: "expires_at_utc");

            migrationBuilder.CreateIndex(
                name: "ux_oauth_states_state",
                table: "oauth_states",
                column: "state",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "google_connections");

            migrationBuilder.DropTable(
                name: "oauth_states");
        }
    }
}
