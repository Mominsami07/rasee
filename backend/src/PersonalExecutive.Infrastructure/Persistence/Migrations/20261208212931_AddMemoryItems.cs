using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalExecutive.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMemoryItems : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "memory_items",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    text = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    category = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    pinned = table.Column<bool>(type: "boolean", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_memory_items", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_memory_items_category",
                table: "memory_items",
                column: "category");

            migrationBuilder.CreateIndex(
                name: "ix_memory_items_pinned_updated_at_utc",
                table: "memory_items",
                columns: new[] { "pinned", "updated_at_utc" });

            // Case-insensitive, trimmed uniqueness EF Core cannot express in the model: a
            // functional unique index. The repository turns its violation into a duplicate answer.
            migrationBuilder.Sql("CREATE UNIQUE INDEX ux_memory_items_text_normalized ON memory_items (lower(trim(text)));");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS ux_memory_items_text_normalized;");

            migrationBuilder.DropTable(
                name: "memory_items");
        }
    }
}
