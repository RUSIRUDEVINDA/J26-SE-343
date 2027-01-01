using Microsoft.EntityFrameworkCore;
using StateLandGovernance.LeaseFileWorkspace.Application;
using StateLandGovernance.LeaseFileWorkspace.Infrastructure;
using StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence;

namespace StateLandGovernance.UnitTests.LeaseFileWorkspace;

public sealed class LeaseFileWorkspaceServiceTests
{
    private static LeaseFileWorkspaceService CreateService(out LeaseFileWorkspaceDbContext db)
    {
        var options = new DbContextOptionsBuilder<LeaseFileWorkspaceDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        db = new LeaseFileWorkspaceDbContext(options);
        return new LeaseFileWorkspaceService(db);
    }

    [Fact]
    public async Task Search_filters_by_district()
    {
        var service = CreateService(out var db);
        await TestLeaseFileFactory.SeedMultipleDistrictsAsync(service, db);

        var results = await service.SearchFilesAsync(
            new LeaseFileSearchQueryDto(null, null, null, "Colombo", null));

        Assert.Equal(2, results.Count);
        Assert.All(results, r => Assert.Equal("Colombo", r.District));
    }

    [Fact]
    public async Task Create_file_allocates_id_and_starts_at_ds_intake()
    {
        var service = CreateService(out _);

        var created = await service.CreateFileAsync(
            new CreateLeaseFileDto(
                null,
                "Green Harvest Pvt Ltd",
                "LF/0901",
                "Gampaha",
                "Negombo",
                "Kochchikade",
                "PV00234567",
                "DS/12",
                "2023",
                "PR/088",
                "2023",
                "LF/0901",
                "2023",
                "Commercial",
                false,
                null));

        Assert.StartsWith("LF-", created.Id);
        Assert.Equal("dsIntake", created.ProcedureStage);
    }

    [Fact]
    public async Task Create_duplicate_id_fails()
    {
        var service = CreateService(out _);
        await TestLeaseFileFactory.CreateSampleAsync(service, "LF-TEST-001");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateFileAsync(
                new CreateLeaseFileDto(
                    "LF-TEST-001",
                    "Other",
                    "LF/1",
                    "Colombo",
                    "Kolonnawa",
                    "Wadulla",
                    "NIC",
                    "DS/1",
                    "2024",
                    "PR/1",
                    "2024",
                    "LF/1",
                    "2024",
                    "Residential",
                    false,
                    null)));
    }

    [Fact]
    public async Task Upload_and_delete_attachment()
    {
        var service = CreateService(out _);
        var file = await TestLeaseFileFactory.CreateSampleAsync(service);
        var content = "pdf-bytes"u8.ToArray();

        var meta = await service.UploadAttachmentAsync(
            file.Id,
            "request-letter",
            "actor-1",
            "letter.pdf",
            "application/pdf",
            content);

        var workflow = await service.GetWorkflowAsync(file.Id, "actor-1");
        Assert.True(workflow.ItemAttachments.ContainsKey("request-letter"));
        Assert.Single(workflow.ItemAttachments["request-letter"]);

        await service.DeleteAttachmentAsync(file.Id, meta.Id);
        workflow = await service.GetWorkflowAsync(file.Id, "actor-1");
        Assert.False(workflow.ItemAttachments.ContainsKey("request-letter"));
    }

    [Fact]
    public async Task Upsert_workflow_rejects_intake_confirm_without_essentials()
    {
        var service = CreateService(out _);
        var file = await TestLeaseFileFactory.CreateSampleAsync(service, "LF-2024-004");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.UpsertWorkflowAsync(
                file.Id,
                "actor-1",
                new UpdateLeaseFileWorkflowDto(
                    AccessChecked: new Dictionary<string, bool>
                    {
                        ["request-letter"] = true,
                    },
                    IncludeChecked: null,
                    DsRecommendation: null,
                    IntakeStepDone: true,
                    ClearanceStepDone: null,
                    PurposeOverride: null)));
    }

    [Fact]
    public void Essential_ids_include_residential_regulation_items()
    {
        var ids = LeaseFileWorkspaceService.EssentialIntakeIds("Residential");
        Assert.Contains("reg-197-note", ids);
        Assert.Contains("gn-certificate", ids);
    }
}