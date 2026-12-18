using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StateLandGovernance.WorkflowGovernance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddImmutableEvaluationRuns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "evaluation_runs",
                schema: "workflow_governance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    lease_case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    governed_document_id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_analysis_id = table.Column<Guid>(type: "uuid", nullable: false),
                    analysis_run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    semantic_provider = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    semantic_model = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ocr_engine = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reference_dataset_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    reference_dataset_version = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    evaluated_pages = table.Column<int>(type: "integer", nullable: false),
                    metrics_json = table.Column<string>(type: "jsonb", nullable: false),
                    fields_json = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_evaluation_runs", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_evaluation_runs_analysis_run",
                schema: "workflow_governance",
                table: "evaluation_runs",
                column: "analysis_run_id");

            migrationBuilder.CreateIndex(
                name: "ix_evaluation_runs_case_created",
                schema: "workflow_governance",
                table: "evaluation_runs",
                column: "lease_case_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "evaluation_runs",
                schema: "workflow_governance");
        }
    }
}
