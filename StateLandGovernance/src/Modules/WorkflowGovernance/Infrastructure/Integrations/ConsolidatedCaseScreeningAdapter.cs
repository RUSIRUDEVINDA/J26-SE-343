namespace StateLandGovernance.WorkflowGovernance.Infrastructure.Integrations;

using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using StateLandGovernance.GovernanceIntelligence.Application.Interfaces;
using StateLandGovernance.GovernanceIntelligence.Application.Screening.Commands;
using StateLandGovernance.GovernanceIntelligence.Application.Screening.Contracts;
using StateLandGovernance.GovernanceIntelligence.Application.Screening.Interfaces;
using StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;
using StateLandGovernance.WorkflowGovernance.Application.Interfaces;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Integrations.Mappers;

public sealed class CaseScreeningOptions
{
    public string C1BaseUrl { get; set; } = "http://localhost:5264";
    public bool EnableDevelopmentSpatialMocks { get; set; }
    public string? DevelopmentSpatialFixturePath { get; set; }
}

public sealed class UnavailableScreeningEvidenceProvider : IScreeningEvidenceProvider
{
    public Task<ScreeningEvidenceContext> ReadAsync(Guid caseId, Guid? parcelId, CancellationToken ct)
        => Task.FromResult(new ScreeningEvidenceContext(null, null, null, new[] {
            "Source-backed complaint/objection, occupation, dispute, inheritance and prior-activity evidence states are unavailable. Unknown cannot be sent to C4 as false.",
            "Authoritative concurrent-application and adjacent-lease coverage is unavailable. An empty query or omitted array is not proof of no conflict.",
            "C1's parcel/constraints/relationships read contracts do not establish authoritative parcel-overlap clearance." }));
}

/// <summary>ACL to C4's existing consolidated handler. No screening rules are duplicated here.</summary>
public sealed class ConsolidatedCaseScreeningAdapter(HttpClient http, IOptions<CaseScreeningOptions> options,
    IScreeningEvidenceProvider evidence, IRegulatoryRuleProvider? policy = null,
    OrchestrateGovernanceScreeningCommandHandler? handler = null,
    IConsolidatedGovernanceScreeningStore? consolidatedStore = null,
    IDevelopmentSpatialInputProvider? developmentSpatial = null,
    IDevelopmentRegulatoryInputSource? developmentRegulatory = null) : IConsolidatedCaseScreeningAdapter
{
    private static readonly JsonSerializerOptions Json = CaseScreeningService.JsonOptions;
    public static string Fingerprint<T>(T value) => Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value, Json)))).ToLowerInvariant();

    public async Task<PreparedCaseScreening> PrepareAsync(CaseScreeningSource source, CancellationToken ct)
    {
        _ = policy; // Retain the legacy constructor contract; consolidated policy now comes from C4's approved catalogue port.
        var missing = new List<string>();
        var notes = new List<string>();
        var review = await evidence.ReadAsync(source.CaseId, source.ParcelId, ct);
        var mock = developmentSpatial == null ? null : await developmentSpatial.ReadAsync(source.CaseId, source.ParcelId, ct);
        if (mock != null)
        {
            source = source with { ParcelId = mock.ParcelId };
            // Only spatial input is mocked. Unknown governance/complaint coverage remains unavailable.
            review = review with { SpatialReviewJson = mock.SpatialReviewJson,
                Version = (review.Version ?? "Governance-unavailable") + ":" + mock.Version };
        }
        missing.AddRange(review.MissingInputs);
        // The officer-confirmed case_parcel_links row is the ONLY authoritative case-to-parcel association.
        // A parcel id from the URL or from any evidence record (including an evidence review) is a proposal and never binds the case.
        // Bound ids on the evidence context are deliberately ignored here. The Development spatial mock is a labelled fixture, not an association.
        var confirmed = source.ConfirmedLink is { } link && source.ParcelId == link.ParcelId;
        var notCovered = source.NotCovered is not null && mock == null;
        if (mock == null && !confirmed && !notCovered)
            missing.Add("Association required: An authoritative case-to-parcel association is required. A parcel selected in the browser or recorded in an evidence review is not proof of that association; the assigned officer must confirm it for this case.");
        if (review.Version is null || review.GovernanceJson is null || review.SpatialReviewJson is null)
            missing.Add("A versioned authoritative governance/spatial review evidence source has not been connected.");
        JsonElement? parcel = null, constraints = null, relationships = null;
        if (mock != null) { parcel = mock.Parcel; constraints = JsonSerializer.SerializeToElement(new { mock.Version, mock.Label }); relationships = constraints; }
        else if (notCovered) { /* declared not covered by C1: nothing is read from C1 and no parcel is passed on */ }
        else if (source.ParcelId is null) missing.Add("Select the actual C1 parcel ID linked to this application; proposal location text is not a parcel identifier.");
        else
        {
            var baseUri = new Uri(options.Value.C1BaseUrl.TrimEnd('/') + "/");
            foreach (var suffix in new[] { "", "/constraints", "/relationships" })
            {
                try
                {
                    using var response = await http.GetAsync(new Uri(baseUri, $"api/v1/land/parcels/{source.ParcelId:D}{suffix}"), ct);
                    if (!response.IsSuccessStatusCode) { missing.Add($"C1 parcel{suffix} returned HTTP {(int)response.StatusCode}; spatial evidence is unavailable."); continue; }
                    var content = await response.Content.ReadFromJsonAsync<JsonElement>(Json, ct);
                    if (suffix == "") parcel = content; else if (suffix == "/constraints") constraints = content; else relationships = content;
                }
                catch (HttpRequestException) { missing.Add($"C1 parcel{suffix} service is unavailable."); }
                catch (JsonException) { missing.Add($"C1 parcel{suffix} returned an invalid response contract."); }
                catch (TaskCanceledException) when (!ct.IsCancellationRequested) { missing.Add($"C1 parcel{suffix} lookup timed out."); }
            }
        }
        if (notCovered)
            notes.Add(NoC1SpatialEvidenceNote);
        if (parcel is { } p && (p.ValueKind != JsonValueKind.Object || !p.TryGetProperty("id", out var parcelKey)
            || parcelKey.ValueKind != JsonValueKind.String || !parcelKey.TryGetGuid(out var returnedParcel) || returnedParcel != source.ParcelId))
            missing.Add("C1 returned a different parcel identifier.");
        // Proposal versus the officer-confirmed parcel (C3 only). Not run for the labelled development mock, which is not an association.
        ConsistencyResult? consistency = null;
        if (mock == null && confirmed && parcel.HasValue && source.Snapshot is not null && source.ParcelId is { } checkedParcel)
        {
            var verified = source.Snapshot.Entries.ToDictionary(x => x.FactCode, x => x.EffectiveValue.CanonicalValue, StringComparer.OrdinalIgnoreCase);
            consistency = ProposalParcelConsistency.Evaluate(verified, parcel.Value, source.Snapshot.Id, checkedParcel, source.ExtentAcknowledgements);
            missing.AddRange(consistency.Blocking);
        }
        if (handler is null) missing.Add("C4 consolidated orchestration is not registered in this host.");
        var approvedPolicy = handler == null ? null : await handler.ReadEffectivePolicyAsync(ct);
        var policyBinding = new { sourceReference = approvedPolicy?.SourceReference, version = approvedPolicy?.Version, rules = approvedPolicy?.Rules,
            engineModule = typeof(OrchestrateGovernanceScreeningCommandHandler).Assembly.ManifestModule.ModuleVersionId };
        var policyHash = Fingerprint(policyBinding);
        if (approvedPolicy == null)
            missing.Add("C4 approved active catalogue policy manifest/version is not configured; the legacy baseline cannot establish approval.");
        DevelopmentRegulatoryInput? regulatory = null;
        if (approvedPolicy?.Version.StartsWith("DEV-CATALOGUE:",StringComparison.Ordinal)==true)
        {
            if(mock==null || source.Snapshot==null || developmentRegulatory==null)
                missing.Add("Structured catalogue demonstration requires a designated Development source and reviewed snapshot.");
            else regulatory=await developmentRegulatory.ReadAsync(source.CaseId,source.Snapshot.Id,source.Snapshot.DocumentVersionId,ct);
            if(regulatory==null) missing.Add("Structured catalogue demonstration inputs are unavailable.");
        }
        var bindings = new { source, parcel, constraints, relationships, review, regulatory, policy = policyBinding,
            isDevelopmentMock = mock != null, spatialProvenance = mock,
            consistency = consistency is null ? null : new { consistency.ExtentDigest, acknowledgement = consistency.Acknowledgement } };
        var bindingJson = JsonSerializer.Serialize(bindings, Json);
        var hash = Fingerprint(bindings);
        string? inputJson = null;
        if (source.Snapshot is null) missing.Add("Verified facts are unavailable for the C4 request contract.");
        else
        {
            var facts = source.Snapshot.Entries.ToDictionary(x => x.FactCode, x => x.EffectiveValue.CanonicalValue, StringComparer.OrdinalIgnoreCase);
            if (source.Snapshot.Entries.Any(e => (e.HumanEvidence?.PageNumber ?? source.FactEvidence?.SingleOrDefault(f => f.Id == e.SourceExtractedFactId)?.PageNumber) is null or <= 0))
                missing.Add("Every submitted verified fact requires its existing exact-version source page; page numbers will not be invented.");
            foreach (var code in new[] { "applicant_name", "proposed_land_use", "land_extent", "land_extent_unit", "requested_lease_period", "investment_amount", "investment_currency", "district", "divisional_secretariat_division" })
                if (!facts.TryGetValue(code, out var value) || string.IsNullOrWhiteSpace(value)) missing.Add($"C4 screening input requires the verified fact '{code}'. This is not a proposal-section requirement.");
            if (missing.Count == 0 && (parcel.HasValue || notCovered))
            {
                try { inputJson = BuildInput(source, parcel, review, hash);
                    var input = JsonSerializer.Deserialize<GovernanceScreeningCaseInputDto>(inputJson, Json)!;
                    inputJson = JsonSerializer.Serialize(input with { FullInputFingerprint = hash, EffectivePolicyVersion = approvedPolicy!.Version,
                        EvidenceVersion = review.Version, IsDevelopmentSpatialMock = mock != null,
                        DevelopmentRegulatoryInput = regulatory==null ? null : JsonSerializer.Deserialize<StateLandGovernance.GovernanceIntelligence.Application.DTOs.ProposalComplianceInputDto>(regulatory.InputJson,Json),
                        DevelopmentRegulatoryInputVersion = regulatory?.Version,
                        DevelopmentRegulatorySourceReference = regulatory?.SourceReference }, Json); }
                catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException or FormatException or JsonException)
                { missing.Add("C4 input contract is incomplete: " + ex.Message); }
            }
        }
        return new(hash, policyHash, inputJson, missing.Distinct().ToList(), bindingJson, mock != null, mock?.Label,
            (consistency?.Notes ?? []).Concat(notes).ToList(), consistency?.ExtentDigest, consistency?.ExtentAcknowledgementRequired ?? false);
    }

    // Called only after coverage checks. Missing fields never acquire default false/empty evidence.
    /// <summary>Shown on the case, the screening panel and the Commissioner review when the assigned officer declared that C1 holds no parcel.</summary>
    public const string NoC1SpatialEvidenceNote = "No C1 spatial evidence: the assigned officer declared that C1 has no parcel for this proposal. Spatial rules are assessed without C1 data and stay as missing information.";
    /// <summary>C4's contract needs a non-empty parcel id and cadastral number. For a case declared not covered by C1 these are labelled placeholders, never C1 data
    /// (development assumption, pending owner confirmation with the C4 owner).</summary>
    public const string NotCoveredParcelIdPrefix = "NOT-COVERED-BY-C1:";
    public const string NotCoveredCadastralNumber = "NOT-COVERED-BY-C1";

    public static string BuildInput(CaseScreeningSource source, JsonElement? parcelOrNull, ScreeningEvidenceContext review, string fingerprint)
    {
        var notCovered = parcelOrNull is null && source.NotCovered is not null;
        var snapshot = source.Snapshot ?? throw new InvalidOperationException("A verified snapshot is required.");
        var facts = snapshot.Entries.ToDictionary(x => x.FactCode, x => x.EffectiveValue.CanonicalValue, StringComparer.OrdinalIgnoreCase);
        var governance = JsonSerializer.Deserialize<GovernanceEvidence>(review.GovernanceJson!, Json)
            ?? throw new InvalidOperationException("Governance evidence is unavailable.");
        var spatialReview = notCovered && review.SpatialReviewJson is null ? new SpatialReviewEvidence("", null, null, null) : JsonSerializer.Deserialize<SpatialReviewEvidence>(review.SpatialReviewJson!, Json)
            ?? throw new InvalidOperationException("Spatial review is unavailable.");
        if (string.IsNullOrWhiteSpace(governance.SourceReference) || governance.ContemporaneousComplaints is null
            || governance.ConcurrentApplications is null || (!notCovered && (spatialReview.AdjacentLeases is null || spatialReview.SpatialConstraints is null
            || spatialReview.HasOverlappingParcels is null || string.IsNullOrWhiteSpace(spatialReview.SourceReference)))
            || governance.VerifiedLegalDisputeFlag is null || governance.UnauthorizedOccupationFlag is null
            || governance.ObjectionReceivedFlag is null || governance.FamilyOrInheritanceClaimFlag is null || governance.DocumentedPriorActivityFlag is null)
            throw new InvalidOperationException("Authoritative review must explicitly cover every boolean and collection; unknown is not absence.");
        var extent = LandExtentNormalizer.TryNormalizeToHectares(facts["land_extent"], facts["land_extent_unit"]);
        var years = LeasePeriodNormalizer.TryParseYears(facts["requested_lease_period"]);
        var investment = InvestmentNormalizer.NormalizeInvestment(facts["investment_amount"], facts["investment_currency"]);
        if (extent is null or <= 0 || years is null or <= 0 || investment.Amount is null || !investment.IsLkr)
            throw new InvalidOperationException("Verified extent, lease duration or investment/currency cannot be normalized to C4's contract without inventing values.");
        var parcel = parcelOrNull ?? default;
        JsonElement area = default; string? unit = null; C1ParcelEvidenceDto? parcelEvidence = null; var confirmedParcel = false;
        if (!notCovered)
        {
            var loc = parcel.GetProperty("location");
            var spatial = parcel.GetProperty("spatial");
            area = parcel.GetProperty("area");
            var areaUnit = area.GetProperty("unit");
            // Numeric values are the published C1 AreaUnit contract (1 m², 2 ha, 3 acres).
            unit = areaUnit.ValueKind == JsonValueKind.Number ? areaUnit.GetInt32() switch
                { 1 => "m2", 2 => "ha", 3 => "acres", _ => null } : areaUnit.GetString();
            var parcelExtent = LandExtentNormalizer.TryNormalizeToHectares(
                area.GetProperty("value").GetDecimal().ToString(System.Globalization.CultureInfo.InvariantCulture), unit);
            if (parcelExtent is null or <= 0) throw new InvalidOperationException("C1 parcel extent/unit is unavailable or unsupported.");
            confirmedParcel = source.ConfirmedLink is { } confirmedLink && confirmedLink.ParcelId == source.ParcelId;
            parcelEvidence = new C1ParcelEvidenceDto(source.ParcelId!.Value.ToString("D"),
                parcel.GetProperty("identifier").GetProperty("cadastralNumber").GetString()!, parcelExtent.Value,
                loc.GetProperty("province").GetString()!, loc.GetProperty("district").GetString()!, loc.GetProperty("divisionalSecretariat").GetString()!,
                ResolveGnDivision(parcel, loc),
                spatial.GetProperty("coordinateSystem").GetString()!, spatial.GetProperty("centroidLatitude").GetDouble(),
                spatial.GetProperty("centroidLongitude").GetDouble(), spatial.TryGetProperty("boundaryPolygon", out var boundary) && boundary.ValueKind != JsonValueKind.Null ? boundary.GetRawText() : null,
                SpatialConstraints: spatialReview.SpatialConstraints, AdjacentLeases: spatialReview.AdjacentLeases,
                HasOverlappingParcels: spatialReview.HasOverlappingParcels.Value, OverlapDetails: spatialReview.SourceReference);
        }
        // C4 reads DocumentType as the evidence id of NPD-EVD-001 and flags duplicates. Every entry shares one source kind, so the fact code is added
        // to keep each id unique. Development assumption, pending owner confirmation: C4 uses DocumentType only as that id.
        var references = snapshot.Entries.Select(x => new ScreeningDocumentReferenceDto($"{x.SourceKind}:{x.FactCode}",
            x.FactCode, $"/api/workflow-governance/cases/{source.CaseId:D}/documents/{snapshot.GovernedDocumentId:D}/versions/{snapshot.DocumentVersionId:D}/download",
            x.HumanEvidence?.PageNumber ?? source.FactEvidence?.SingleOrDefault(f => f.Id == x.SourceExtractedFactId)?.PageNumber
                ?? throw new InvalidOperationException("Verified fact page provenance is required."), x.FactCode)).ToList();
        var input = new GovernanceScreeningCaseInputDto(source.CaseId.ToString("D"), source.ApplicationReference,
            snapshot.DocumentVersionId.ToString("D"), snapshot.Id, snapshot.PublishedAt, notCovered ? NotCoveredParcelIdPrefix + source.CaseId.ToString("D") : source.ParcelId!.Value.ToString("D"),
            parcelEvidence?.CadastralNumber ?? NotCoveredCadastralNumber, facts["applicant_name"], LandUseNormalizer.TryNormalizeLandUse(facts["proposed_land_use"]) ?? facts["proposed_land_use"],
            extent.Value, years.Value, investment.Amount.Value, investment.Currency!, governance.ZoningArea,
            facts["district"], facts["divisional_secretariat_division"], parcelEvidence?.Province ?? "", references,
            governance.VerifiedLegalDisputeFlag.Value, governance.UnauthorizedOccupationFlag.Value,
            governance.ObjectionReceivedFlag.Value, governance.FamilyOrInheritanceClaimFlag.Value, governance.DocumentedPriorActivityFlag.Value,
            governance.ContemporaneousComplaints, governance.FinancialAssessmentReference, parcelEvidence, governance.ConcurrentApplications,
            LeaseFacts: governance.LeaseFacts,
            UnauthorizedConstructionFlag: governance.UnauthorizedConstructionFlag,
            LandType: FactOrNull(facts, "proposed_land_use"),
            AllocationDetails: confirmedParcel
                ? $"C1 parcel {parcelEvidence.CadastralNumber}; extent {area.GetProperty("value").GetDecimal().ToString(System.Globalization.CultureInfo.InvariantCulture)} {unit} (from the officer-confirmed C1 parcel)"
                : null,
            PolicyAlignmentExplanation: FactOrNull(facts, "project_purpose") ?? FactOrNull(facts, "project_description"),
            LocationDescription: FactOrNull(facts, "land_location"),
            WorkflowRunId: source.ActiveExecutionId);
        return JsonSerializer.Serialize(input, Json);
    }

    /// <summary>A verified fact value, or null when the fact is absent or blank. Nothing is guessed.</summary>
    private static string? FactOrNull(IReadOnlyDictionary<string, string> facts, string code) =>
        facts.TryGetValue(code, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

    // C1's ParcelGnDivisionMappingStatus.SourceCodeAndMapMarkerAgree (StateLandGovernance.LandIntelligence.Domain.Enums, value 1).
    // C3 must not reference C1 code, so the published contract value is repeated here. C1 returns the enum as a number;
    // the name is accepted as well. Any other status (differ, outside Colombo, missing code) is NOT used.
    private const int GnMappingAgreeStatusCode = 1;
    private const string GnMappingAgreeStatusName = "SourceCodeAndMapMarkerAgree";

    /// <summary>
    /// The parcel's own Grama Niladhari division is used as before. Only when it is blank, the GN name from C1's
    /// own division mapping is used, and only when C1 marks that mapping as agreed by the source code and the map marker.
    /// Everything else keeps today's value (null or blank). Nothing is guessed or fuzzy-matched, and a missing or malformed
    /// mapping never throws.
    /// </summary>
    internal static string? ResolveGnDivision(JsonElement parcel, JsonElement location)
    {
        var own = location.TryGetProperty("gramaNiladhariDivision", out var gn) ? gn.GetString() : null;
        return string.IsNullOrWhiteSpace(own) ? AgreedMappedGnName(parcel) ?? own : own;
    }

    private static string? AgreedMappedGnName(JsonElement parcel)
    {
        try
        {
            if (parcel.ValueKind != JsonValueKind.Object || !parcel.TryGetProperty("gnDivisionMapping", out var mapping)
                || mapping.ValueKind != JsonValueKind.Object || !mapping.TryGetProperty("status", out var status)) return null;
            var agreed = status.ValueKind switch
            {
                JsonValueKind.Number => status.TryGetInt32(out var code) && code == GnMappingAgreeStatusCode,
                JsonValueKind.String => string.Equals(status.GetString(), GnMappingAgreeStatusName, StringComparison.OrdinalIgnoreCase),
                _ => false
            };
            if (!agreed || !mapping.TryGetProperty("primaryAssignment", out var primary) || primary.ValueKind != JsonValueKind.Object
                || !primary.TryGetProperty("gnName", out var name) || name.ValueKind != JsonValueKind.String) return null;
            var value = name.GetString();
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }
        catch (Exception e) when (e is InvalidOperationException or FormatException) { return null; }
    }

    public async Task EnsureCanEvaluateAsync(PreparedCaseScreening prepared, CancellationToken ct)
    {
        if (prepared.MissingInputs.Count != 0 || prepared.InputJson is null) throw new InvalidOperationException("Screening inputs are incomplete.");
        var input = JsonSerializer.Deserialize<GovernanceScreeningCaseInputDto>(prepared.InputJson, Json)!;
        if (handler is null) throw new InvalidOperationException("C4 consolidated orchestration is unavailable.");
        if (consolidatedStore is null) throw new InvalidOperationException("C4 cache provenance cannot be checked.");
        var cached = await consolidatedStore.FindByIdempotencyKeyAsync(input.CaseId, input.ProposalVersion,
            OrchestrateGovernanceScreeningCommandHandler.ComputeSnapshotHash(input), ct);
        if (cached is not null && !HasFullBinding(cached, input))
            throw new InvalidOperationException("C4 has a cached result whose full input/policy fingerprint cannot be verified. Reassessment requires a C4 full-input idempotency contract; proposal version identity is preserved.");
    }
    public async Task<JsonElement> EvaluateAsync(PreparedCaseScreening prepared, CancellationToken ct)
    {
        await EnsureCanEvaluateAsync(prepared, ct);
        var input = JsonSerializer.Deserialize<GovernanceScreeningCaseInputDto>(prepared.InputJson!, Json)!;
        var requestedAssessmentId = Guid.NewGuid();
        var result = await handler!.HandleAsync(new(input, requestedAssessmentId), ct);
        if (!HasFullBinding(result, input))
            throw new InvalidOperationException("C4 result/cache does not carry the exact complete current input, policy and evidence contract.");
        if (result.SnapshotSha256 != OrchestrateGovernanceScreeningCommandHandler.ComputeSnapshotHash(input))
            throw new InvalidOperationException("C4 returned a different input hash.");
        if (result.FullInputFingerprint != input.FullInputFingerprint || result.EffectivePolicyVersion != input.EffectivePolicyVersion || result.EvidenceVersion != input.EvidenceVersion)
            throw new InvalidOperationException("C4 did not echo the exact full-input/policy/evidence bindings.");
        return JsonSerializer.SerializeToElement(result, Json);
    }

    public static bool HasFullBinding(ConsolidatedGovernanceScreeningResultDto result, GovernanceScreeningCaseInputDto input) =>
        result.AssessmentId != Guid.Empty && input.FullInputFingerprint is { Length: 64 } &&
        !string.IsNullOrWhiteSpace(input.EffectivePolicyVersion) && !string.IsNullOrWhiteSpace(input.EvidenceVersion) &&
        result.CaseId == input.CaseId && result.VerifiedFactSnapshotId == input.VerifiedFactSnapshotId &&
        result.ProposalVersion == input.ProposalVersion && result.SnapshotSha256 == OrchestrateGovernanceScreeningCommandHandler.ComputeSnapshotHash(input) &&
        result.FullInputFingerprint == input.FullInputFingerprint && result.EffectivePolicyVersion == input.EffectivePolicyVersion &&
        result.EvidenceVersion == input.EvidenceVersion;
}

public sealed record GovernanceEvidence(string SourceReference, bool? VerifiedLegalDisputeFlag,
    bool? UnauthorizedOccupationFlag, bool? ObjectionReceivedFlag, bool? FamilyOrInheritanceClaimFlag,
    bool? DocumentedPriorActivityFlag, IReadOnlyList<ScreeningComplaintEvidenceDto>? ContemporaneousComplaints,
    IReadOnlyList<ConcurrentApplicationEvidenceDto>? ConcurrentApplications,
    string? ZoningArea = null, string? FinancialAssessmentReference = null, StateLandLeaseFactsDto? LeaseFacts = null,
    bool? UnauthorizedConstructionFlag = null);
public sealed record SpatialReviewEvidence(string SourceReference, bool? HasOverlappingParcels,
    IReadOnlyList<C1AdjacentLeaseEvidenceDto>? AdjacentLeases, IReadOnlyList<C1SpatialConstraintItemDto>? SpatialConstraints);
