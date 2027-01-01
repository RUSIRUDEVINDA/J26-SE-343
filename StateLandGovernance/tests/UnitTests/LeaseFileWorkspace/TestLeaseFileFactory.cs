using StateLandGovernance.LeaseFileWorkspace.Application;
using StateLandGovernance.LeaseFileWorkspace.Infrastructure;
using StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence;

namespace StateLandGovernance.UnitTests.LeaseFileWorkspace;

internal static class TestLeaseFileFactory
{
    public static async Task<LeaseFileDetailDto> CreateSampleAsync(
        LeaseFileWorkspaceService service,
        string? id = null,
        string district = "Colombo")
    {
        return await service.CreateFileAsync(
            new CreateLeaseFileDto(
                id,
                "Nimal Perera",
                "LF/WS/COL/1182",
                district,
                district == "Colombo" ? "Kolonnawa" : "Negombo",
                "Wadulla",
                "199512345678",
                "DS/44",
                "2024",
                "PR/210",
                "2024",
                "LF/1182",
                "2024",
                "Residential",
                false,
                true));
    }

    public static async Task SeedMultipleDistrictsAsync(
        LeaseFileWorkspaceService service,
        LeaseFileWorkspaceDbContext db)
    {
        await CreateSampleAsync(service, "LF-2024-001", "Colombo");
        await CreateSampleAsync(service, "LF-2024-002", "Colombo");
        await CreateSampleAsync(service, "LF-2024-003", "Gampaha");
        _ = db;
    }
}