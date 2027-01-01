using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence;

#nullable disable

namespace StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LeaseFileWorkspaceDbContext))]
[Migration("20261207200000_AddWorkflowStageDetails")]
public partial class AddWorkflowStageDetails : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "StageDetailsJson",
            schema: "lease_file_workspace",
            table: "lease_file_workflow_sessions",
            type: "jsonb",
            nullable: false,
            defaultValue: "{}");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "StageDetailsJson",
            schema: "lease_file_workspace",
            table: "lease_file_workflow_sessions");
    }
}