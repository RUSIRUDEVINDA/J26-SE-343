using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence;

#nullable disable

namespace StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LeaseFileWorkspaceDbContext))]
[Migration("20261218120000_AddChecklistAttachments")]
public partial class AddChecklistAttachments : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "lease_file_checklist_attachments",
            schema: "lease_file_workspace",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                LeaseFileId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                ChecklistItemId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                FileName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                ContentType = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                SizeBytes = table.Column<int>(type: "integer", nullable: false),
                Content = table.Column<byte[]>(type: "bytea", nullable: false),
                UploadedByActorId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                UploadedUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_lease_file_checklist_attachments", x => x.Id);
                table.ForeignKey(
                    name: "FK_lease_file_checklist_attachments_lease_files_LeaseFileId",
                    column: x => x.LeaseFileId,
                    principalSchema: "lease_file_workspace",
                    principalTable: "lease_files",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_lease_file_checklist_attachments_LeaseFileId_ChecklistItemId",
            schema: "lease_file_workspace",
            table: "lease_file_checklist_attachments",
            columns: new[] { "LeaseFileId", "ChecklistItemId" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "lease_file_checklist_attachments",
            schema: "lease_file_workspace");
    }
}