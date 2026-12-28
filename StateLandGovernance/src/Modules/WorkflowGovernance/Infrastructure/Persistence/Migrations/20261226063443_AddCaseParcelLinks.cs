using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StateLandGovernance.WorkflowGovernance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCaseParcelLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "case_parcel_link_events",
                schema: "workflow_governance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    link_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    previous_parcel_id = table.Column<Guid>(type: "uuid", nullable: true),
                    parcel_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    occurred_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_case_parcel_link_events", x => x.id);
                    table.ForeignKey(
                        name: "FK_case_parcel_link_events_lease_cases_case_id",
                        column: x => x.case_id,
                        principalSchema: "workflow_governance",
                        principalTable: "lease_cases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "case_parcel_links",
                schema: "workflow_governance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    parcel_id = table.Column<Guid>(type: "uuid", nullable: false),
                    confirmed_by_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    confirmed_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    source = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    supersedes_link_id = table.Column<Guid>(type: "uuid", nullable: true),
                    revoked_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    revoked_by = table.Column<Guid>(type: "uuid", nullable: true),
                    row_version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_case_parcel_links", x => x.id);
                    table.ForeignKey(
                        name: "FK_case_parcel_links_lease_cases_case_id",
                        column: x => x.case_id,
                        principalSchema: "workflow_governance",
                        principalTable: "lease_cases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_case_parcel_link_events_case_id_occurred_at_utc",
                schema: "workflow_governance",
                table: "case_parcel_link_events",
                columns: new[] { "case_id", "occurred_at_utc" });

            migrationBuilder.CreateIndex(
                name: "ux_case_parcel_links_case_row_version",
                schema: "workflow_governance",
                table: "case_parcel_links",
                columns: new[] { "case_id", "row_version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_case_parcel_links_one_active_per_case",
                schema: "workflow_governance",
                table: "case_parcel_links",
                column: "case_id",
                unique: true,
                filter: "revoked_at_utc IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "case_parcel_link_events",
                schema: "workflow_governance");

            migrationBuilder.DropTable(
                name: "case_parcel_links",
                schema: "workflow_governance");
        }
    }
}
