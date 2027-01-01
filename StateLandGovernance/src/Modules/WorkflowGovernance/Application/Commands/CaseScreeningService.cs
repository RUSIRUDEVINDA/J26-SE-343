namespace StateLandGovernance.WorkflowGovernance.Application.Commands;

using System.Text.Json;
using StateLandGovernance.BuildingBlocks.CQRS;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;
using StateLandGovernance.WorkflowGovernance.Application.Exceptions;
using StateLandGovernance.WorkflowGovernance.Application.Interfaces;
using StateLandGovernance.WorkflowGovernance.Application.Mappings;
using StateLandGovernance.WorkflowGovernance.Application.Screening;
using StateLandGovernance.WorkflowGovernance.Domain.DocumentAnalysis;
using StateLandGovernance.WorkflowGovernance.Domain.DocumentCompleteness;
using StateLandGovernance.WorkflowGovernance.Domain.LeaseCases;

public sealed class CaseScreeningService(ILeaseCaseRepository cases, IGovernedDocumentRepository documents,
    IDocumentAnalysisRepository analyses, IDocumentCompletenessAssessmentRepository completeness,
    IDocumentRequirementProvider requirements, IProposalTemplateProvider templates,
    IConsolidatedCaseScreeningAdapter adapter,
    ICommandHandler<RequestScreeningCommand, ScreeningResultDto> requestHandler,
    ICommandHandler<RecordScreeningResultCommand, ScreeningResultDto> recordHandler,
    IScreeningInputRefresh? inputRefresh = null, ICorrectionRepository? screeningRecords = null,
    ICaseParcelLinkReader? parcelLinks = null, IWorkflowExecutionStore? executions = null,
    IWorkflowGovernanceUnitOfWork? unit = null, Screening.ScreeningRuleApplicability? applicability = null) : ICaseScreeningReadiness
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    public const string ExtentAcknowledgementPurpose = "ProposalParcelExtentAcknowledgement";

    public async Task<ScreeningInputRevision> ReadInputRevisionAsync(Guid caseId, Guid snapshotId, Guid? parcelId, CancellationToken ct)
    {
        var (_, source, prepared, missing) = await LoadAsync(caseId, snapshotId, parcelId, ct);
        return new(source.Snapshot?.Id ?? Guid.Empty, prepared, missing);
    }

    /// <summary>Explicit empty clears; an omitted parcel restores the stored one only while no officer-confirmed link exists.</summary>
    public static Guid? DefaultProposedParcel(Guid? requested, Guid? stored, bool hasConfirmedLink) =>
        requested == Guid.Empty ? null : requested ?? (hasConfirmedLink ? null : stored);

    public async Task<CaseScreeningState> GetAsync(Guid caseId, Guid? snapshotId, Guid? parcelId, CancellationToken ct)
    {
        StoredCaseScreening? stored = null;
        var existingCase = await cases.GetByIdAsync(new(caseId), ct) ?? throw new LeaseCaseNotFoundException(caseId);
        try { stored = JsonSerializer.Deserialize<StoredCaseScreening>(existingCase.LatestScreening?.Remarks ?? "null", JsonOptions); }
        catch (JsonException) { /* A legacy compliance-only result is not a consolidated assessment. */ }
        if (existingCase.LatestScreening?.Remarks is { } remarks)
        {
            try
            {
                using var reference = JsonDocument.Parse(remarks);
                if (reference.RootElement.TryGetProperty("schema", out var schema) && schema.GetString() == "c3-c4-reference-v1" &&
                    reference.RootElement.TryGetProperty("recordId", out var recordId) && recordId.TryGetGuid(out var id) && screeningRecords != null)
                {
                    var record = await screeningRecords.GetAsync(caseId, id, ct);
                    if (record?.Purpose == "CaseScreeningAssessment" && record.PayloadJson != null)
                        stored = JsonSerializer.Deserialize<StoredCaseScreening>(record.PayloadJson, JsonOptions);
                }
            }
            catch (JsonException) { /* Legacy remarks are not a durable consolidated reference. */ }
        }
        if (stored?.Schema != "c3-c4-v1" || stored.Assessment.ValueKind != JsonValueKind.Object) stored = null;
        // Explicit empty selection clears a persisted mock/parcel; omitted selection restores it on refresh.
        // A stored assessment may be for an older parcel. When an officer-confirmed link exists the stored parcel is not a proposal, so it
        // must not be reported as a "Parcel mismatch" (found in the 2026-12-28 real-mode run after the link replaced an older assessment's parcel).
        var hasConfirmedLink = parcelLinks is not null && await parcelLinks.GetActiveAsync(caseId, ct) is { IsNotCovered: false };
        parcelId = DefaultProposedParcel(parcelId, stored?.ParcelId, hasConfirmedLink);
        var (leaseCase, source, prepared, missing) = await LoadAsync(caseId, snapshotId, parcelId, ct);
        var current = IsStoredCurrent(stored, source, prepared, missing);
        // A stale result is never turned into a decision. Rules that lack input keep activation blocked and are listed for the officer.
        var decision = current && stored is not null ? ScreeningDecisionMapper.Decide(stored.Assessment, applicability ?? ScreeningRuleApplicability.AllApply, ScreeningInputCoverage.FromInput(stored.InputJson)) : null;
        var stateMissing = decision?.Kind == ScreeningDecisionKinds.NeedsMoreInformation ? missing.Concat(decision.MissingRuleInputs).ToList() : missing;
        return new(caseId, leaseCase.Revision, source.Snapshot?.Id, source.ParcelId,
            missing.Count > 0 ? "BlockedIncomplete" : stored is null
                ? leaseCase.LatestScreening?.Outcome == StateLandGovernance.WorkflowGovernance.Domain.Screening.ScreeningOutcome.Pending ? "Pending" : "ReadyForScreening"
                : current ? "Assessed" : "Stale",
            current, stateMissing, stored, prepared.IsDevelopmentSpatialMock, prepared.SpatialProvenanceLabel, source.ConfirmedLink is not null,
            prepared.Notes, prepared.ExtentAcknowledgementRequired, decision,
            (applicability ?? ScreeningRuleApplicability.AllApply).Profile, (applicability ?? ScreeningRuleApplicability.AllApply).Label);
    }

    /// <summary>
    /// An officer acknowledges that the proposal's extent differs from the confirmed parcel's by more than the tolerance.
    /// Stored as a new, never-edited record (who, when, reason) bound by digest to the snapshot, parcel and both extents,
    /// so a changed fact or parcel makes it stale automatically. Development assumption, pending owner confirmation.
    /// </summary>
    public async Task<CaseScreeningState> AcknowledgeExtentAsync(Guid caseId, AcknowledgeExtentRequest request, Guid officerId, CancellationToken ct)
    {
        if (officerId == Guid.Empty) throw new UnauthorizedAccessException("An authenticated officer identity is required.");
        if (screeningRecords == null || unit == null) throw new InvalidOperationException("Durable C3 screening record storage is unavailable.");
        var reason = request.Reason?.Trim() ?? "";
        if (reason.Length is < 10 or > 500 || reason.Any(char.IsControl))
            throw new ArgumentException("A reason of 10 to 500 characters is required.");
        var (_, _, prepared, _) = await LoadAsync(caseId, request.VerifiedFactSnapshotId, request.ParcelId, ct);
        if (!prepared.ExtentAcknowledgementRequired || prepared.ExtentDigest is null)
            throw new InvalidOperationException("There is no extent difference to acknowledge for this case, verified snapshot and confirmed parcel.");
        var at = DateTime.UtcNow;
        await screeningRecords.SaveAsync(new CorrectionRecord { Id = Guid.NewGuid(), LeaseCaseId = caseId, Purpose = ExtentAcknowledgementPurpose,
            RequestedBy = officerId, CreatedAtUtc = at, DueDateUtc = at, Status = "Acknowledged",
            PayloadJson = JsonSerializer.Serialize(new ExtentAcknowledgementDto(prepared.ExtentDigest, officerId, at, reason), JsonOptions) }, ct);
        await unit.CommitAsync(ct);
        return await GetAsync(caseId, request.VerifiedFactSnapshotId, request.ParcelId, ct);
    }

    public async Task<CaseScreeningState> RunAsync(Guid caseId, StartCaseScreeningRequest request, Guid requestingOfficerId, CancellationToken ct)
    {
        if (requestingOfficerId == Guid.Empty) throw new UnauthorizedAccessException("An authenticated officer identity is required.");
        if (screeningRecords == null) throw new InvalidOperationException("Durable C3 screening result storage is unavailable.");
        var (leaseCase, source, prepared, missing) = await LoadAsync(caseId, request.VerifiedFactSnapshotId, request.ParcelId, ct);
        if (leaseCase.Revision != request.ExpectedCaseRevision)
            throw new LeaseCaseConcurrencyException(caseId, request.ExpectedCaseRevision, leaseCase.Revision);
        if (missing.Count > 0)
            return new(caseId, leaseCase.Revision, source.Snapshot?.Id, source.ParcelId, "BlockedIncomplete", false, missing, null,
                prepared.IsDevelopmentSpatialMock, prepared.SpatialProvenanceLabel, source.ConfirmedLink is not null);
        await adapter.EnsureCanEvaluateAsync(prepared, ct);
        var pending = await requestHandler.HandleAsync(new(caseId, leaseCase.Revision, Remarks:
            JsonSerializer.Serialize(new { schema = "c3-c4-pending-v1", requestingOfficerId,
                source.CaseId, snapshotId = source.Snapshot!.Id, prepared.InputFingerprint, prepared.PolicyFingerprint }, JsonOptions)), ct);
        // C4 performs one consolidated orchestration. There are no separate frontend sub-engine calls.
        var result = await adapter.EvaluateAsync(prepared, ct);
        ValidateResultBinding(result, source, prepared);
        var fresh = inputRefresh == null
            ? await ReadInputRevisionAsync(caseId, request.VerifiedFactSnapshotId, request.ParcelId, ct)
            : await inputRefresh.ReadAsync(caseId, request.VerifiedFactSnapshotId, request.ParcelId, ct);
        if (fresh.MissingInputs.Count > 0 || fresh.SnapshotId != source.Snapshot?.Id
            || fresh.Prepared.InputFingerprint != prepared.InputFingerprint || fresh.Prepared.PolicyFingerprint != prepared.PolicyFingerprint)
            throw new InvalidOperationException("Screening inputs changed during evaluation. The result was not accepted as current.");
        var stored = new StoredCaseScreening("c3-c4-v1", caseId, source.Snapshot!.Id, source.ParcelId,
            prepared.InputFingerprint, prepared.PolicyFingerprint, result, prepared.InputJson, prepared.BindingJson, requestingOfficerId);
        // Cleared continues. Missing input on an applicable rule keeps activation blocked (officer or system supplies it). A non-compliant,
        // review or conditional result is recorded as Advisory so the execution can start, and WorkflowExecutionService then stops it for
        // the Commissioner (the case is never silently continued). Development assumption, pending owner confirmation.
        var outcome = ScreeningDecisionMapper.Decide(result, applicability ?? ScreeningRuleApplicability.AllApply, ScreeningInputCoverage.FromInput(prepared.InputJson)).Kind switch
        {
            ScreeningDecisionKinds.Cleared => "Cleared",
            ScreeningDecisionKinds.CommissionerReview => "Advisory",
            _ => "Blocked"
        };
        var assessmentId = result.GetProperty("assessmentId").GetGuid();
        var recordId = Guid.NewGuid(); var at = DateTime.UtcNow;
        await screeningRecords.SaveAsync(new CorrectionRecord { Id = recordId, LeaseCaseId = caseId, Purpose = "CaseScreeningAssessment",
            RequestedBy = requestingOfficerId, CreatedAtUtc = at, DueDateUtc = at, Status = outcome,
            PayloadJson = JsonSerializer.Serialize(stored, JsonOptions) }, ct);
        // The record and compact aggregate reference commit together through the existing shared C3 unit of work.
        // Domain remarks remain bounded; complete findings/evidence/provenance are never truncated.
        await recordHandler.HandleAsync(new(caseId, pending.ScreeningResultId, source.Snapshot.Id, outcome,
            leaseCase.Revision, assessmentId, JsonSerializer.Serialize(new { schema = "c3-c4-reference-v1", recordId, assessmentId }, JsonOptions)), ct);
        return await GetAsync(caseId, source.Snapshot.Id, source.ParcelId, ct);
    }

    public static void ValidateResultBinding(JsonElement result, CaseScreeningSource source, PreparedCaseScreening prepared)
    {
        using var input = JsonDocument.Parse(prepared.InputJson ?? throw new InvalidOperationException("Screening input is incomplete."));
        try
        {
        if (result.GetProperty("assessmentId").GetGuid() == Guid.Empty
            || !Guid.TryParse(result.GetProperty("caseId").GetString(), out var caseId) || caseId != source.CaseId
            || result.GetProperty("verifiedFactSnapshotId").GetGuid() != source.Snapshot?.Id
            || result.GetProperty("proposalVersion").GetString() != input.RootElement.GetProperty("proposalVersion").GetString())
            throw new InvalidOperationException("C4 result does not match the requested case, verified snapshot and input version.");
        }
        catch (Exception ex) when (ex is KeyNotFoundException or FormatException)
        {
            throw new InvalidOperationException("C4 returned an incomplete or malformed case/snapshot binding.", ex);
        }
    }

    /// <summary>The workflow run id is passed to C4 for its referral but is not part of "the facts changed": starting the execution must not make a current screening stale.</summary>
    public static string? WithoutRunId(string? inputJson)
    {
        if (inputJson is null) return null;
        try
        {
            if (System.Text.Json.Nodes.JsonNode.Parse(inputJson) is not System.Text.Json.Nodes.JsonObject o) return inputJson;
            o.Remove("workflowRunId");
            return o.ToJsonString();
        }
        catch (JsonException) { return inputJson; }
    }

    public static bool IsStoredCurrent(StoredCaseScreening? stored, CaseScreeningSource source,
        PreparedCaseScreening prepared, IReadOnlyList<string> missing)
    {
        if (stored is null || stored.Schema != "c3-c4-v1" || missing.Count != 0
            || stored.CaseId != source.CaseId || stored.SnapshotId != source.Snapshot?.Id
            || stored.ParcelId != source.ParcelId || stored.InputFingerprint != prepared.InputFingerprint
            || stored.PolicyFingerprint != prepared.PolicyFingerprint || stored.InputJson is null || stored.SourceBindingsJson is null
            || WithoutRunId(stored.InputJson) != WithoutRunId(prepared.InputJson) || stored.SourceBindingsJson != prepared.BindingJson) return false;
        try { ValidateResultBinding(stored.Assessment, source, prepared); return true; }
        catch (InvalidOperationException) { return false; }
    }

    public static bool IsSnapshotCurrentFor(Guid caseId, VerifiedFactSnapshotDto snapshot,
        GovernedDocumentDto? document, DocumentAnalysisDto? analysis)
    {
        var version = document?.Versions.SingleOrDefault(v => v.Id == document.ActiveVersionId);
        return document?.LeaseCaseId == caseId && document.Id == snapshot.GovernedDocumentId
            && document.ActiveVersionId == snapshot.DocumentVersionId
            && version?.ChecksumValue == snapshot.ChecksumValue && version.ChecksumAlgorithm == snapshot.ChecksumAlgorithm
            && analysis?.Id == snapshot.DocumentAnalysisId && analysis.GovernedDocumentId == document.Id
            && analysis.DocumentVersionId == snapshot.DocumentVersionId
            && analysis.ChecksumValue == snapshot.ChecksumValue && analysis.ChecksumAlgorithm == snapshot.ChecksumAlgorithm
            && analysis.ActiveRun?.Id == snapshot.AnalysisRunId && analysis.ActiveRun.State == "Completed"
            && analysis.ActiveRun.Result?.Id == snapshot.AnalysisRunResultId;
    }

    private async Task<(LeaseCase Case, CaseScreeningSource Source, PreparedCaseScreening Prepared, List<string> Missing)>
        LoadAsync(Guid caseId, Guid? expectedSnapshot, Guid? parcelId, CancellationToken ct)
    {
        var leaseCase = await cases.GetByIdAsync(new(caseId), ct) ?? throw new LeaseCaseNotFoundException(caseId);
        if (expectedSnapshot.HasValue && expectedSnapshot != leaseCase.CurrentVerifiedFactSnapshotId)
            throw new InvalidOperationException("The requested verified snapshot is not current for this case.");
        var missing = new List<string>();
        var docs = (await documents.GetByLeaseCaseIdAsync(new(caseId), ct)).Where(d => CaseInputDocuments.IsIntakeInput(d.LogicalCategory)).ToList();
        var docDtos = docs.Select(GovernedDocumentMapper.ToDto).OrderBy(d => d.Id).ToList();
        VerifiedFactSnapshotDto? snapshot = null;
        IReadOnlyList<CandidateFactDto>? factEvidence = null;
        if (leaseCase.CurrentVerifiedFactSnapshotId == Guid.Empty) missing.Add("A published, linked human-verified fact snapshot is required.");
        else
        {
            var domainSnapshot = await analyses.GetSnapshotByIdAsync(new(leaseCase.CurrentVerifiedFactSnapshotId), ct);
            if (domainSnapshot is null) missing.Add("The linked verified snapshot cannot be retrieved.");
            else
            {
                snapshot = FactVerificationMapper.ToDto(domainSnapshot);
                var document = docs.SingleOrDefault(d => d.Id == domainSnapshot.GovernedDocumentId);
                var analysis = await analyses.GetByIdAsync(domainSnapshot.DocumentAnalysisId, ct);
                var analysisDto = analysis is null ? null : DocumentAnalysisMapper.ToDto(analysis);
                factEvidence = analysisDto?.ActiveRun?.Result?.ExtractedCandidateFacts
                    .Where(f => snapshot.Entries.Any(e => e.SourceExtractedFactId == f.Id)).ToList();
                if (!IsSnapshotCurrentFor(caseId, snapshot, document is null ? null : GovernedDocumentMapper.ToDto(document), analysisDto))
                    missing.Add("The verified snapshot must belong to this case and its active document version and analysis run.");
                if (snapshot.SnapshotOutcome != "VerifiedFacts" || snapshot.PublishedFactCount == 0)
                    missing.Add("The snapshot contains no publishable verified facts for screening.");
            }
        }
        var latestDocs = (await completeness.GetByLeaseCaseIdAsync(new(caseId), ct)).OrderByDescending(x => x.AssessedAt).FirstOrDefault();
        if (latestDocs is null)
            missing.Add("Supporting-document completeness has not been assessed. Run Check A using the applicable configured requirement set.");
        else if (await requirements.GetRequirementSetAsync(latestDocs.RequirementSetIdentifier, latestDocs.RequirementSetVersion, ct) is null)
            missing.Add("Requirements not configured: the supporting-document assessment requirement set is unavailable.");
        if (latestDocs is null || latestDocs.Outcome != CompletenessAssessmentOutcome.Complete
            || !latestDocs.AssessedDocuments.Select(x => x.DocumentVersionId.Value).ToHashSet().SetEquals(docs.Select(x => x.ActiveVersionId.Value)))
            missing.Add("A current, complete supporting-document assessment is required.");
        var proposal = leaseCase.GetLatestRecordedProposalContentAssessment();
        var currentTemplate = proposal is null ? null : await templates.GetTemplateAsync(proposal.SourceBinding.TemplateId, proposal.SourceBinding.TemplateVersion, ct);
        if (proposal is null)
            missing.Add("Proposal-content completeness has not been assessed. Run Check B using the applicable configured template, then obtain officer confirmation.");
        else if (currentTemplate is null)
            missing.Add("Requirements not configured: the proposal assessment template is unavailable.");
        // Screening readiness honours the same officer-accepted correction overlay as workflow
        // planning (AcceptedCorrectionResolution.SatisfiesCompletenessGate). Without this the two
        // gates disagree: planning would accept a case whose remaining requirements were all
        // resolved by accepted corrections while screening still reported it incomplete.
        // Currency, template digest and officer confirmation are unchanged and still mandatory.
        var acceptedCorrectionSections = screeningRecords is null
            ? (IReadOnlySet<string>)new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            : AcceptedCorrectionResolution.SectionIds(await screeningRecords.ListAsync(caseId, ct));
        if (proposal is null || !AcceptedCorrectionResolution.SatisfiesCompletenessGate(proposal, acceptedCorrectionSections)
            || currentTemplate?.DefinitionDigest != proposal.TemplateSnapshot.DefinitionDigest
            || !docs.Any(d => d.Id == proposal.SourceBinding.ProposalDocumentId && d.ActiveVersionId == proposal.SourceBinding.DocumentVersionId))
            missing.Add("A current, explicitly confirmed complete proposal-content assessment is required.");
        var completenessBinding = JsonSerializer.Serialize(new { documentAssessment = latestDocs?.Id.Value,
            documentRevision = latestDocs?.Revision, requirementSet = latestDocs?.RequirementSetIdentifier,
            requirementVersion = latestDocs?.RequirementSetVersion, proposalAssessment = proposal?.Id.Value,
            proposalTemplate = proposal?.TemplateSnapshot.TemplateId.Value, proposalTemplateVersion = proposal?.TemplateSnapshot.TemplateVersion,
            proposalDefinitionDigest = proposal?.TemplateSnapshot.DefinitionDigest }, JsonOptions);
        // The officer-confirmed link is the only authoritative case-to-parcel association. A parcel passed from the page is a proposal.
        var link = parcelLinks is null ? null : await parcelLinks.GetActiveAsync(caseId, ct);
        NotCoveredByC1Declaration? notCovered = null;
        if (link is { IsNotCovered: true })
        {
            // "C1 has no parcel for this proposal": no parcel is bound and nothing is read from C1. A declaration made for older verified facts is stale.
            if (snapshot is not null && link.BoundSnapshotId == snapshot.Id)
                notCovered = new(link.Id, snapshot.Id, link.ConfirmedByActorId, link.ConfirmedAtUtc, link.Reason);
            else missing.Add("The \"not covered by C1\" declaration was made for earlier verified facts. Declare it again for the current facts, or confirm a C1 parcel.");
            parcelId = null;
            link = null;
        }
        if (link is not null)
        {
            if (parcelId is { } proposed && proposed != link.ParcelId)
                missing.Add("Parcel mismatch: The parcel proposed on the page or in an evidence review is not the officer-confirmed parcel for this case. Change the confirmed parcel first, or clear the selection.");
            parcelId = link.ParcelId;
        }
        var acknowledgements = new List<ExtentAcknowledgementDto>();
        if (screeningRecords is not null)
            foreach (var record in (await screeningRecords.ListAsync(caseId, ct)).Where(r => r.Purpose == ExtentAcknowledgementPurpose && r.PayloadJson != null).OrderBy(r => r.CreatedAtUtc))
            {
                try { if (JsonSerializer.Deserialize<ExtentAcknowledgementDto>(record.PayloadJson!, JsonOptions) is { } ack) acknowledgements.Add(ack); }
                catch (JsonException) { /* an unreadable record never acknowledges anything */ }
            }
        var run = executions is null ? null : await executions.GetAsync(caseId, ct);
        Guid? activeExecutionId = run is { Status: not StateLandGovernance.WorkflowGovernance.Domain.WorkflowExecution.WorkflowExecutionStatus.Completed } ? run.Id.Value : null;
        var source = new CaseScreeningSource(caseId, leaseCase.ApplicationReference, snapshot, docDtos, parcelId, completenessBinding, factEvidence,
            link is null ? null : new ConfirmedParcelLink(link.Id, link.ParcelId, link.ConfirmedByActorId, link.ConfirmedAtUtc), activeExecutionId, acknowledgements, notCovered);
        var prepared = await adapter.PrepareAsync(source, ct);
        missing.AddRange(prepared.MissingInputs);
        return (leaseCase, source, prepared, missing.Distinct().ToList());
    }
}
