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
        await LeaseFileWorkspaceSeeder.SeedAsync(db);

        var results = await service.SearchFilesAsync(
            new LeaseFileSearchQueryDto(null, null, null, "Colombo", null));

        Assert.True(results.Count >= 2);
        Assert.All(results, r => Assert.Equal("Colombo", r.District));
    }

    [Fact]
    public async Task Upsert_workflow_rejects_intake_confirm_without_essentials()
    {
        var service = CreateService(out var db);
        await LeaseFileWorkspaceSeeder.SeedAsync(db);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.UpsertWorkflowAsync(
                "LF-2024-004",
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