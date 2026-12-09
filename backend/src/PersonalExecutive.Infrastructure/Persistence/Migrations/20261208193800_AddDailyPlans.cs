using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalExecutive.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDailyPlans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "daily_plans",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    model = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    summary = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    blocks_json = table.Column<string>(type: "text", nullable: false),
                    assumptions_json = table.Column<string>(type: "text", nullable: false),
                    dropped_count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_daily_plans", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "plan_suggestions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    plan_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    value = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    error_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    decided_at_utc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_plan_suggestions", x => x.id);
                    table.ForeignKey(
                        name: "FK_plan_suggestions_daily_plans_plan_id",
                        column: x => x.plan_id,
                        principalTable: "daily_plans",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_daily_plans_date_created_at_utc",
                table: "daily_plans",
                columns: new[] { "date", "created_at_utc" });

            migrationBuilder.CreateIndex(
                name: "IX_plan_suggestions_plan_id",
                table: "plan_suggestions",
                column: "plan_id");

            migrationBuilder.CreateIndex(
                name: "ix_plan_suggestions_status_plan_id",
                table: "plan_suggestions",
                columns: new[] { "status", "plan_id" });

            migrationBuilder.CreateIndex(
                name: "ix_plan_suggestions_task_id",
                table: "plan_suggestions",
                column: "task_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "plan_suggestions");

            migrationBuilder.DropTable(
                name: "daily_plans");
        }
    }
}
