using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence;

#nullable disable

namespace StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LeaseFileWorkspaceDbContext))]
[Migration("20261207120000_InitialLeaseFileWorkspace")]
public partial class InitialLeaseFileWorkspace : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(name: "lease_file_workspace");

        migrationBuilder.CreateTable(
            name: "lease_files",
            schema: "lease_file_workspace",
            columns: table => new
            {
                Id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                LeadFileNo = table.Column<string>(type: "text", nullable: false),
                District = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                DivisionalSecretariat = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                GnDivision = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                IdNo = table.Column<string>(type: "text", nullable: false),
                DsFileNo = table.Column<string>(type: "text", nullable: false),
                DsFileYear = table.Column<string>(type: "text", nullable: false),
                ProvFileNo = table.Column<string>(type: "text", nullable: false),
                ProvFileYear = table.Column<string>(type: "text", nullable: false),
                LeadFileNoDetail = table.Column<string>(type: "text", nullable: false),
                LeadFileYear = table.Column<string>(type: "text", nullable: false),
                Purpose = table.Column<string>(type: "text", nullable: false),
                ProcedureStage = table.Column<string>(type: "text", nullable: false),
                RequiresMinisterApproval = table.Column<bool>(type: "boolean", nullable: false),
                KachcharyQualified = table.Column<bool>(type: "boolean", nullable: true),
                DefaultIntakeCheckedIdsJson = table.Column<string>(type: "jsonb", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_lease_files", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "lease_file_workflow_sessions",
            schema: "lease_file_workspace",
            columns: table => new
            {
                LeaseFileId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                ActorId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                AccessCheckedJson = table.Column<string>(type: "jsonb", nullable: false),
                IncludeCheckedJson = table.Column<string>(type: "jsonb", nullable: false),
                DsRecommendation = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                IntakeStepDone = table.Column<bool>(type: "boolean", nullable: false),
                ClearanceStepDone = table.Column<bool>(type: "boolean", nullable: false),
                PurposeOverride = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                UpdatedUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_lease_file_workflow_sessions", x => new { x.LeaseFileId, x.ActorId });
            });

        migrationBuilder.CreateTable(
            name: "lease_file_clearances",
            schema: "lease_file_workspace",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                LeaseFileId = table.Column<string>(type: "character varying(32)", nullable: false),
                Panel = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                ExternalId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Reference = table.Column<string>(type: "text", nullable: false),
                Summary = table.Column<string>(type: "text", nullable: false),
                SortOrder = table.Column<int>(type: "integer", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_lease_file_clearances", x => x.Id);
                table.ForeignKey(
                    name: "FK_lease_file_clearances_lease_files_LeaseFileId",
                    column: x => x.LeaseFileId,
                    principalSchema: "lease_file_workspace",
                    principalTable: "lease_files",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_lease_file_clearances_LeaseFileId_Panel_SortOrder",
            schema: "lease_file_workspace",
            table: "lease_file_clearances",
            columns: new[] { "LeaseFileId", "Panel", "SortOrder" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "lease_file_clearances", schema: "lease_file_workspace");
        migrationBuilder.DropTable(name: "lease_file_workflow_sessions", schema: "lease_file_workspace");
        migrationBuilder.DropTable(name: "lease_files", schema: "lease_file_workspace");
    }
}