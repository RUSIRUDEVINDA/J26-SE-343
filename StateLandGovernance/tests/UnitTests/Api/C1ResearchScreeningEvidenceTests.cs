using System.Text.Json;
using StateLandGovernance.Api.Security;
using StateLandGovernance.GovernanceIntelligence.Application.Screening.Contracts;
using StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Integrations;
using Xunit;

namespace StateLandGovernance.UnitTests.Api;

/// <summary>Component 1 findings and seed values are combined without losing which is which.</summary>
public sealed class C1ResearchScreeningEvidenceTests
{
    private static ResearchSeed LoadSeed()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "src", "Api", C1ResearchScreeningEvidence.DefaultSeedFile)))
            directory = directory.Parent;
        Assert.NotNull(directory);
        var json = File.ReadAllText(Path.Combine(directory!.FullName, "src", "Api", C1ResearchScreeningEvidence.DefaultSeedFile));
        return JsonSerializer.Deserialize<ResearchSeed>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    private static (GovernanceEvidence Governance, SpatialReviewEvidence Spatial) Read(string? governance, string? spatial) =>
        (JsonSerializer.Deserialize<GovernanceEvidence>(governance!, CaseScreeningService.JsonOptions)!,
         JsonSerializer.Deserialize<SpatialReviewEvidence>(spatial!, CaseScreeningService.JsonOptions)!);

    [Fact]
    public void SeedFile_IsLabelledAsSeedAndCoversOnlyTheTwelveAcreCase()
    {
        var seed = LoadSeed();

        Assert.StartsWith("SEED DATA", seed.Label);
        Assert.Equal([C1ResearchScreeningEvidence.TwelveAcreCase], seed.CaseIds);
        Assert.Equal(seed.Scenarios.Count, seed.Scenarios.Select(s => s.ParcelId).Distinct().Count());
    }

    [Fact]
    public void Component1FindingsAreUsedAsReadAndSeedValuesAreDeclared()
    {
        var seed = LoadSeed();
        var scenario = seed.Scenarios.Single(s => s.Name == "competing-requests");
        var request = new ConcurrentApplicationEvidenceDto("request-1", "Not disclosed", "Lease-interest request (purpose not disclosed)",
            DateTimeOffset.UnixEpoch, "C1 lease-interest status 2");

        var context = C1ResearchScreeningEvidence.Build(seed, scenario, new C1ParcelFindings(true, [request]),
            C1ResearchScreeningEvidence.TwelveAcreCase, scenario.ParcelId);
        var (governance, spatial) = Read(context.GovernanceJson, context.SpatialReviewJson);

        Assert.Empty(context.MissingInputs);
        Assert.Equal(C1ResearchScreeningEvidence.TwelveAcreCase, context.BoundCaseId);
        Assert.Equal(scenario.ParcelId, context.BoundParcelId);
        Assert.StartsWith("C1-DATA+SEED", context.Version);
        Assert.True(spatial.HasOverlappingParcels);
        Assert.Equal("request-1", Assert.Single(governance.ConcurrentApplications!).ConcurrentCaseId);
        Assert.Contains("SEED (not real)", governance.SourceReference);
        Assert.Contains("From Component 1 data", spatial.SourceReference);
    }

    [Fact]
    public void SeededDisputeScenarioCarriesItsFlagsAndSeedMarkers()
    {
        var seed = LoadSeed();
        var scenario = seed.Scenarios.Single(s => s.Name == "seeded-dispute");

        var context = C1ResearchScreeningEvidence.Build(seed, scenario, new C1ParcelFindings(false, []),
            C1ResearchScreeningEvidence.TwelveAcreCase, scenario.ParcelId);
        var (governance, spatial) = Read(context.GovernanceJson, context.SpatialReviewJson);

        Assert.True(governance.VerifiedLegalDisputeFlag);
        Assert.False(spatial.HasOverlappingParcels);
        Assert.All(governance.ContemporaneousComplaints!, c => Assert.StartsWith("SEED", c.ComplaintId));
        Assert.All(spatial.AdjacentLeases!, l => Assert.StartsWith("SEED", l.LeaseReference));
        Assert.All(spatial.SpatialConstraints!, c => Assert.StartsWith("SEED", c.Description));
    }
}
