using System.Data;
using System.Data.Common;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using StateLandGovernance.GovernanceIntelligence.Application.DTOs;
using StateLandGovernance.GovernanceIntelligence.Application.Screening.Contracts;
using StateLandGovernance.LandIntelligence.Infrastructure.Persistence;
using StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;
using StateLandGovernance.WorkflowGovernance.Application.Interfaces;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Integrations;

namespace StateLandGovernance.Api.Security;

/// <summary>Seed values for one research scenario. Everything here is SEED data, never a real record.</summary>
public sealed record ResearchSeedScenario(
    string Name,
    Guid ParcelId,
    bool VerifiedLegalDisputeFlag,
    bool UnauthorizedOccupationFlag,
    bool ObjectionReceivedFlag,
    bool FamilyOrInheritanceClaimFlag,
    bool DocumentedPriorActivityFlag,
    IReadOnlyList<ScreeningComplaintEvidenceDto>? Complaints,
    IReadOnlyList<C1AdjacentLeaseEvidenceDto>? AdjacentLeases,
    IReadOnlyList<C1SpatialConstraintItemDto>? SpatialConstraints,
    StateLandLeaseFactsDto? LeaseFacts = null);

public sealed record ResearchSeed(string Label, IReadOnlyList<Guid> CaseIds, IReadOnlyList<ResearchSeedScenario> Scenarios);

/// <summary>Values read from Component 1's database for one parcel.</summary>
public sealed record C1ParcelFindings(bool HasOverlappingParcels, IReadOnlyList<ConcurrentApplicationEvidenceDto> ConcurrentApplications);

/// <summary>
/// Development research evidence: parcel overlap and competing lease-interest requests are read from Component 1's data;
/// every other state comes from an explicit, labelled seed file. Any case or parcel not listed in the seed falls through
/// to the existing fixture provider, which reports the evidence as unavailable. Never active outside Development.
/// </summary>
public sealed class C1ResearchScreeningEvidence(
    PortalResearchEvidence fallback,
    DevelopmentAccounts accounts,
    IHostEnvironment env,
    IConfiguration config,
    IServiceProvider services) : IScreeningEvidenceProvider
{
    public const string DefaultSeedFile = "c1-research-screening.seed.json";
    public static readonly Guid TwelveAcreCase = Guid.Parse("de4c0000-0000-4000-8000-000000000041");

    public async Task<ScreeningEvidenceContext> ReadAsync(Guid caseId, Guid? parcelId, CancellationToken cancellationToken)
    {
        if (!env.IsDevelopment() || !accounts.Enabled || parcelId is null)
            return await fallback.ReadAsync(caseId, parcelId, cancellationToken);

        var seed = await LoadSeedAsync(cancellationToken);
        var scenario = seed?.CaseIds.Contains(caseId) == true
            ? seed.Scenarios.SingleOrDefault(s => s.ParcelId == parcelId)
            : null;
        if (seed is null || scenario is null)
            return await fallback.ReadAsync(caseId, parcelId, cancellationToken);

        C1ParcelFindings findings;
        try { findings = await ReadParcelAsync(services, parcelId.Value, cancellationToken); }
        catch (Exception e) when (e is DbException or InvalidOperationException)
        {
            return new ScreeningEvidenceContext(null, null, null,
                ["Component 1 parcel overlap and lease-interest records could not be read; unknown is not absence."]);
        }

        return Build(seed, scenario, findings, caseId, parcelId.Value);
    }

    /// <summary>Combines Component 1 findings with the seed scenario and records which is which.</summary>
    public static ScreeningEvidenceContext Build(ResearchSeed seed, ResearchSeedScenario scenario, C1ParcelFindings findings, Guid caseId, Guid parcelId)
    {
        var source = $"RESEARCH SCENARIO '{scenario.Name}'. From Component 1 data: parcel boundary overlap and competing lease-interest requests. " +
                     $"SEED (not real): dispute, occupation, objection, inheritance, prior activity, complaints, adjacent leases, spatial constraints, lease application facts and the case-to-parcel link. {seed.Label}";
        var governance = new GovernanceEvidence(source,
            scenario.VerifiedLegalDisputeFlag, scenario.UnauthorizedOccupationFlag, scenario.ObjectionReceivedFlag,
            scenario.FamilyOrInheritanceClaimFlag, scenario.DocumentedPriorActivityFlag,
            scenario.Complaints ?? [], findings.ConcurrentApplications, LeaseFacts: scenario.LeaseFacts);
        var spatial = new SpatialReviewEvidence(source, findings.HasOverlappingParcels,
            scenario.AdjacentLeases ?? [], scenario.SpatialConstraints ?? []);
        return new ScreeningEvidenceContext($"C1-DATA+SEED-3:{scenario.Name}",
            JsonSerializer.Serialize(governance, CaseScreeningService.JsonOptions),
            JsonSerializer.Serialize(spatial, CaseScreeningService.JsonOptions), [], caseId, parcelId);
    }

    private async Task<ResearchSeed?> LoadSeedAsync(CancellationToken ct)
    {
        var path = Path.Combine(env.ContentRootPath, config["CaseScreening:ResearchSeedPath"] ?? DefaultSeedFile);
        if (!File.Exists(path)) return null;
        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<ResearchSeed>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web), ct);
    }

    internal static async Task<C1ParcelFindings> ReadParcelAsync(IServiceProvider services, Guid parcelId, CancellationToken ct)
    {
        var db = services.GetService<LandIntelligenceDbContext>()
                 ?? throw new InvalidOperationException("Component 1 storage is not configured.");
        var connection = db.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened) await connection.OpenAsync(ct);
        try
        {
            // Overlap of more than one square metre with any other registered parcel.
            await using var overlap = Command(connection, parcelId, """
                select exists(
                  select 1 from land_intelligence.land_parcels a
                  join land_intelligence.land_parcels b on b."Id" <> a."Id" and ST_Intersects(a."Boundary", b."Boundary")
                  where a."Id" = @parcel
                    and ST_Area(ST_Intersection(ST_MakeValid(a."Boundary"), ST_MakeValid(b."Boundary"))::geography) > 1)
                """);
            var hasOverlap = (bool)(await overlap.ExecuteScalarAsync(ct) ?? throw new InvalidOperationException("Overlap query returned nothing."));

            // Open requests only (statuses 5, 7 and 8 are closed). No applicant or free-text fields are read.
            await using var requests = Command(connection, parcelId, """
                select "Id", "Status", coalesce("SubmittedAtUtc", "CreatedAtUtc")
                from land_intelligence.lease_interest_requests
                where "LandParcelId" = @parcel and "Status" not in (5, 7, 8)
                order by 3, 1
                """);
            var concurrent = new List<ConcurrentApplicationEvidenceDto>();
            await using var reader = await requests.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                concurrent.Add(new ConcurrentApplicationEvidenceDto(
                    reader.GetGuid(0).ToString("D"), "Not disclosed", "Lease-interest request (purpose not disclosed)",
                    reader.GetFieldValue<DateTimeOffset>(2), $"C1 lease-interest status {reader.GetInt32(1)}"));
            }
            return new C1ParcelFindings(hasOverlap, concurrent);
        }
        finally
        {
            if (opened) await connection.CloseAsync();
        }
    }

    private static DbCommand Command(DbConnection connection, Guid parcelId, string sql)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        var parameter = command.CreateParameter();
        parameter.ParameterName = "parcel";
        parameter.Value = parcelId;
        command.Parameters.Add(parameter);
        return command;
    }
}
