namespace StateLandGovernance.WorkflowGovernance.Application.Commands;

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;
using StateLandGovernance.WorkflowGovernance.Application.Exceptions;
using StateLandGovernance.WorkflowGovernance.Application.Interfaces;
using StateLandGovernance.WorkflowGovernance.Application.Mappings;
using StateLandGovernance.WorkflowGovernance.Domain.LeaseCases;
using StateLandGovernance.WorkflowGovernance.Domain.WorkflowPlanning;
using StateLandGovernance.WorkflowGovernance.Domain.WorkflowPlanning.Routing;

public sealed class WorkflowPlanningService(ILeaseCaseRepository cases, IDocumentAnalysisRepository analyses,
    IGovernedDocumentRepository documents,
    IWorkflowPlanningStore store, IWorkflowGovernanceUnitOfWork unitOfWork, TimeProvider clock,
    ICorrectionRepository? corrections = null, ICaseScreeningReadiness? screening = null)
{
    /// <summary>
    /// Institutions the reviewed rules suggest but do not add, for the DS to consider. Computed on read from the verified facts and
    /// the plan's own stored policy: never written to the plan, never part of its binding, and never a reason to block anything.
    /// </summary>
    public static IReadOnlyList<PlanSuggestion> BuildSuggestions(RoutingPolicyDto? policy, IReadOnlyDictionary<string, string> facts,
        IEnumerable<string> participating)
    {
        if (policy?.ProjectRouting?.RuleSet is not { } ruleSet) return [];
        RuleEvaluation evaluation;
        try { evaluation = RoutingRuleEngine.Evaluate(ruleSet, facts); }
        catch (InvalidOperationException) { return []; }   // the area check already reports this as a planning blocker
        var taken = new HashSet<string>(participating, StringComparer.OrdinalIgnoreCase);
        return (evaluation.Suggested ?? new Dictionary<string, IReadOnlyList<RuleCause>>())
            .Where(entry => policy.Institutions.Contains(entry.Key, StringComparer.OrdinalIgnoreCase)
                && !ProjectWorkflowGraph.IsReservedStage(entry.Key)
                && !taken.Contains(entry.Key) && !evaluation.Added.ContainsKey(entry.Key))
            .OrderBy(entry => entry.Key, StringComparer.Ordinal)
            .Select(entry => new PlanSuggestion(entry.Key, entry.Value.Select(c => c.RuleId).Distinct().ToList(),
                string.Join(" ", entry.Value.Select(c => c.Note).Distinct())))
            .ToList();
    }

    private async Task<IReadOnlyList<PlanSuggestion>> SuggestionsAsync(LeaseCase leaseCase, RoutingPolicyDto? policy, WorkflowPlanDto? active, CancellationToken ct)
    {
        // Use the policy the active plan was built from when there is one, so a later publication cannot change what the DS is offered.
        var effective = policy;
        if (active is not null && !string.IsNullOrWhiteSpace(active.InputBindingsJson))
        {
            try
            {
                using var stored = JsonDocument.Parse(active.InputBindingsJson);
                if (stored.RootElement.TryGetProperty("policy", out var element))
                    effective = element.Deserialize<RoutingPolicyDto>(CaseScreeningService.JsonOptions) ?? policy;
            }
            catch (JsonException) { }
        }
        if (effective?.ProjectRouting?.RuleSet is null || leaseCase.CurrentVerifiedFactSnapshotId == Guid.Empty) return [];
        var snapshot = await analyses.GetSnapshotByIdAsync(new(leaseCase.CurrentVerifiedFactSnapshotId), ct);
        if (snapshot is null) return [];
        var facts = FactVerificationMapper.ToDto(snapshot).Entries.Where(e => e.EffectiveValue is not null)
            .ToDictionary(e => e.FactCode, e => e.EffectiveValue!.CanonicalValue);
        return BuildSuggestions(effective, facts, active?.Stages.Select(s => s.Institution) ?? []);
    }

    /// <summary>Suggestions for the DS during execution. Read-only.</summary>
    public async Task<IReadOnlyList<PlanSuggestion>> GetSuggestionsAsync(Guid caseId, CancellationToken ct)
    {
        var (leaseCase, policy, _, _, _) = await PrepareAsync(caseId, null, ct);
        var history = await store.GetPlansAsync(caseId, ct);
        var active = history.SingleOrDefault(p => p.Id == leaseCase.ActiveWorkflowPlan?.Id.Value);
        return await SuggestionsAsync(leaseCase, policy, active, ct);
    }

    public async Task<WorkflowPlanningState> GetAsync(Guid caseId, VerifiedAuthorityContext? authority, CancellationToken ct)
    {
        var (leaseCase, policy, binding, inputBindings, missing) = await PrepareAsync(caseId, authority, ct);
        var history = await store.GetPlansAsync(caseId, ct);
        var active = history.SingleOrDefault(p => p.Id == leaseCase.ActiveWorkflowPlan?.Id.Value);
        if (leaseCase.ActiveWorkflowPlan is not null && active is null) missing.Add("The active plan has no durable input bindings; an authorized governed revision is required.");
        if (active is not null && active.Binding != ExpectedBinding(binding, inputBindings, active)) missing.Add("The active workflow plan is stale; generate a governed revision before approval.");
        return new(caseId, leaseCase.Revision, leaseCase.CurrentVerifiedFactSnapshotId == Guid.Empty ? null : leaseCase.CurrentVerifiedFactSnapshotId,
            policy is not null && missing.Count == 0, missing.Distinct().ToList(), binding, active, history,
            authority?.Capabilities.Contains("WorkflowPlanApprover") == true && missing.Count == 0 && active?.Status == "Draft",
            await SuggestionsAsync(leaseCase, policy, active, ct),
            AddableInstitutions(policy, active),
            await AdditionAvailabilityAsync(caseId, authority, active, missing, ct));
    }

    private const string AdditionsKey = "departmentAdditions";

    /// <summary>Institutions in the plan's own policy pool that the DS could still add: not already in the plan, and not part of the fixed approval chain.</summary>
    private static IReadOnlyList<string> AddableInstitutions(RoutingPolicyDto? freshPolicy, WorkflowPlanDto? active)
    {
        var policy = StoredPolicy(active) ?? freshPolicy;
        if (policy?.ProjectRouting is null || active is null) return [];
        var taken = new HashSet<string>(active.Stages.Select(s => s.Institution), StringComparer.OrdinalIgnoreCase);
        return policy.Institutions.Where(i => !ProjectWorkflowGraph.IsReservedStage(i) && !taken.Contains(i))
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(i => i, StringComparer.Ordinal).ToList();
    }

    private static RoutingPolicyDto? StoredPolicy(WorkflowPlanDto? plan)
    {
        if (plan is null || string.IsNullOrWhiteSpace(plan.InputBindingsJson)) return null;
        try
        {
            using var stored = JsonDocument.Parse(plan.InputBindingsJson);
            return stored.RootElement.TryGetProperty("policy", out var element) ? element.Deserialize<RoutingPolicyDto>(CaseScreeningService.JsonOptions) : null;
        }
        catch (JsonException) { return null; }
    }

    private async Task<PlanAdditionAvailability> AdditionAvailabilityAsync(Guid caseId, VerifiedAuthorityContext? authority, WorkflowPlanDto? active,
        IReadOnlyList<string> missing, CancellationToken ct)
    {
        if (await store.HasExecutionAsync(caseId, ct))
            return new(false, "The workflow has started. Add a department from the execution workspace instead. That is possible only after the DS decision and before the Survey or regional stage starts.");
        if (active is null) return new(false, "Generate a workflow plan first. Institutions can be added to a plan once it exists.");
        if (active.Status != "Draft")
            return new(false, "This plan is already approved, so it cannot be changed. Start the workflow and add a department there, or generate a governed revision (a revision rebuilds the plan from the rules, so earlier DS additions must be added again).");
        if (missing.Count > 0) return new(false, "Resolve the items listed above first. Institutions can be added while the plan is a draft and up to date.");
        if (authority?.Capabilities.Contains("WorkflowPlanner") != true) return new(false, "Only the DS reviewer responsible for this case can add institutions to the plan.");
        return new(true, "You can add institutions until the plan is approved. The plan then needs approval again.");
    }

    /// <summary>The binding the active plan should carry now: the fresh input binding, plus the DS additions the plan itself records.</summary>
    private static string? ExpectedBinding(string? freshBinding, string? freshInputs, WorkflowPlanDto? active)
    {
        if (freshInputs is null || active is null || string.IsNullOrWhiteSpace(active.InputBindingsJson)) return freshBinding;
        try
        {
            using var stored = JsonDocument.Parse(active.InputBindingsJson);
            if (!stored.RootElement.TryGetProperty(AdditionsKey, out var additions)) return freshBinding;
            return Fingerprint(WithAdditions(freshInputs, additions));
        }
        catch (JsonException) { return freshBinding; }
    }

    private static string WithAdditions(string inputs, JsonElement additions)
    {
        var map = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(inputs)!;
        map[AdditionsKey] = additions.Clone();
        return JsonSerializer.Serialize(map);
    }

    private static List<PlanAddition> ReadAdditions(string? inputs)
    {
        if (string.IsNullOrWhiteSpace(inputs)) return [];
        using var document = JsonDocument.Parse(inputs);
        return document.RootElement.TryGetProperty(AdditionsKey, out var element)
            ? element.Deserialize<List<PlanAddition>>(CaseScreeningService.JsonOptions) ?? [] : [];
    }

    /// <summary>
    /// Before approval: the DS adds an institution to the draft plan. This is a governed revision (a new plan revision with a new
    /// fingerprint that records who, when, why and the rule ids) and the plan then needs the normal approval step again.
    /// The institution joins the external-review group: it runs in parallel with the other reviews, after DS and before Survey.
    /// </summary>
    public async Task<WorkflowPlanningState> AddInstitutionAsync(Guid caseId, AddPlanInstitutionRequest request,
        VerifiedAuthorityContext authority, CancellationToken ct)
    {
        if (await store.HasExecutionAsync(caseId, ct))
            throw new InvalidOperationException("The workflow has started. Add a department through the execution workspace instead.");
        var (leaseCase, _, binding, inputBindings, missing) = await PrepareAsync(caseId, authority, ct);
        CheckVersion(leaseCase, request.VerifiedFactSnapshotId, request.ExpectedCaseRevision);
        if (missing.Count > 0 || binding is null || inputBindings is null) throw new InvalidOperationException(string.Join(" ", missing));
        CheckPlan(leaseCase, request.ExpectedPlanId, request.ExpectedPlanRevision);
        var history = await store.GetPlansAsync(caseId, ct);
        var old = history.SingleOrDefault(p => p.Id == leaseCase.ActiveWorkflowPlan!.Id.Value)
            ?? throw new InvalidOperationException("The active plan has no durable input bindings; an authorized governed revision is required.");
        if (old.Status != "Draft") throw new InvalidOperationException("The plan is already approved and cannot be changed. Start the workflow and add a department there.");
        if (old.Binding != ExpectedBinding(binding, inputBindings, old)) throw new InvalidOperationException("The active workflow plan is stale; generate a governed revision first.");
        var reason = request.Reason?.Trim() ?? "";
        if (reason.Length == 0) throw new InvalidOperationException("Adding an institution requires a reason.");
        if (reason.Length > 400) throw new InvalidOperationException("The reason must be 400 characters or fewer.");
        var policy = StoredPolicy(old) ?? throw new InvalidOperationException("The plan has no stored routing policy.");
        var institution = new InstitutionCode(request.Institution).Value;
        if (policy.ProjectRouting is null || !policy.Institutions.Contains(institution, StringComparer.OrdinalIgnoreCase) || ProjectWorkflowGraph.IsReservedStage(institution))
            throw new InvalidOperationException("That institution is not in this plan's versioned pool of institutions that can be added.");
        if (old.Stages.Any(s => string.Equals(s.Institution, institution, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("That institution is already in the plan.");
        var now = clock.GetUtcNow().UtcDateTime;
        var active = leaseCase.ActiveWorkflowPlan!;
        var ds = active.Stages.Single(s => s.StageCode.Value == "DS");
        var added = new WorkflowStage(new(StableId(old.Binding + ":EXTERNAL_" + institution)), new("EXTERNAL_" + institution), new(institution),
            WorkflowStageType.Review, policy.StandardCapability, new("DS_GOVERNED_ADDITION"), "Added by DS: " + reason, null, false, new[] { ds.Id });
        var stages = active.Stages.Select(s => s.StageCode.Value == "SURVEY"
            ? new WorkflowStage(s.Id, s.StageCode, s.InstitutionCode, s.StageType, s.RequiredOfficerCapability, s.RoutingReasonCode,
                s.ReasonDescription, s.TargetDurationDays, s.IsFinalDecision, s.Prerequisites.Append(added.Id)) : s).Append(added).ToList();
        var replacement = new WorkflowPlan(new(Guid.NewGuid()), leaseCase.Id, WorkflowPlanSource.RuleBased, active.VerifiedFactSnapshotId,
            active.DocumentCompletenessAssessmentId, active.RuleSetReference, null, now, stages);
        leaseCase.ReviseWorkflowPlan(replacement, authority.ToDomain(), reason);
        var additions = ReadAdditions(old.InputBindingsJson);
        additions.Add(new PlanAddition(institution, reason, request.RuleIds?.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct().ToList() ?? [], authority.ActorId, now));
        var inputJson = WithAdditions(inputBindings, JsonSerializer.SerializeToElement(additions, CaseScreeningService.JsonOptions));
        await store.SaveAsync(caseId, old with { Status = "Superseded", Revision = leaseCase.WorkflowPlanHistory.Single(p => p.Id.Value == old.Id).Revision,
            RevisionReason = reason, SupersededBy = authority.ActorId, SupersededAt = now }, ct);
        await store.SaveAsync(caseId, old with { Id = replacement.Id.Value, Revision = replacement.Revision, Status = "Draft", GeneratedBy = authority.ActorId,
            ApprovedBy = null, ApprovedAt = null, CreatedAt = now, SupersededAt = null, SupersededBy = null, RevisionReason = reason,
            Binding = Fingerprint(inputJson), InputBindingsJson = inputJson,
            Stages = stages.Select(s => new PlanStageDto(s.Id.Value, s.StageCode.Value, s.InstitutionCode.Value, s.RequiredOfficerCapability,
                s.StageType.ToString(), s.Prerequisites.Select(p => p.Value).ToList(), s.TargetDurationDays, s.ReasonDescription)).ToList() }, ct);
        await unitOfWork.CommitAsync(ct);
        return await GetAsync(caseId, authority, ct);
    }

    private async Task<(LeaseCase Case, RoutingPolicyDto? Policy, string? Binding, string? InputBindings, List<string> Missing)> PrepareAsync(
        Guid caseId, VerifiedAuthorityContext? authority, CancellationToken ct)
    {
        var leaseCase = await cases.GetByIdAsync(new(caseId), ct) ?? throw new LeaseCaseNotFoundException(caseId);
        var missing = new List<string>();
        var currentDocuments = (await documents.GetByLeaseCaseIdAsync(leaseCase.Id, ct))
            .Where(d => CaseInputDocuments.IsIntakeInput(d.LogicalCategory)).ToList();
        var proposalAssessment = leaseCase.GetLatestRecordedProposalContentAssessment();
        var correctionRecords = corrections is null
            ? []
            : (await corrections.ListAsync(caseId, ct)).Where(record => record.Purpose == "Correction").ToList();
        var acceptedCorrectionSections = AcceptedCorrectionResolution.SectionIds(correctionRecords);
        if (proposalAssessment is null) missing.Add("A C3 proposal content assessment is required.");
        else
        {
            var proposal = currentDocuments.SingleOrDefault(d => d.Id == proposalAssessment.SourceBinding.ProposalDocumentId);
            var activeVersion = proposal?.Versions.SingleOrDefault(v => v.Id == proposal.ActiveVersionId);
            var currentBinding = activeVersion is null ? null : new Domain.ProposalContent.ProposalSourceBinding(
                leaseCase.Id, proposal!.Id, activeVersion.Id, activeVersion.Checksum,
                proposalAssessment.SourceBinding.TemplateId, proposalAssessment.SourceBinding.TemplateVersion,
                proposalAssessment.SourceBinding.AssessedAt, proposalAssessment.SourceBinding.ExtractionReference);
            if (currentBinding is null || !leaseCase.IsAssessmentCurrent(proposalAssessment.Id, currentBinding,
                    proposalAssessment.TemplateSnapshot.DefinitionDigest))
                missing.Add("The C3 proposal content assessment is stale for the active proposal version.");
            else if (!AcceptedCorrectionResolution.SatisfiesCompletenessGate(proposalAssessment, acceptedCorrectionSections))
                missing.Add("C3 proposal content completeness must be complete and confirmed.");
        }
        var now = clock.GetUtcNow().UtcDateTime;
        if (authority is null) missing.Add("Verified case-scoped WorkflowPlanner authority is required; officer role alone is insufficient.");
        else authority.ToDomain().EnsureAuthorizes(authority.ActorId, "WorkflowPlanner",
            new(StateLandGovernance.WorkflowGovernance.Domain.Authority.AuthorityScopeKind.LeaseCase, caseId.ToString("D")), now);
        if (await store.HasExecutionAsync(caseId, ct)) missing.Add("Workflow execution is already activated; use its governed change process.");
        if (correctionRecords.Any(r => r.Status != "AcceptedAwaitingReassessment"))
            missing.Add("Workflow is not available while applicant corrections are outstanding.");
        var snapshot = leaseCase.CurrentVerifiedFactSnapshotId == Guid.Empty ? null
            : await analyses.GetSnapshotByIdAsync(new(leaseCase.CurrentVerifiedFactSnapshotId), ct);
        var facts = snapshot is null ? new Dictionary<string,string>() : FactVerificationMapper.ToDto(snapshot).Entries
            .Where(e => e.EffectiveValue is not null).ToDictionary(e => e.FactCode, e => e.EffectiveValue!.CanonicalValue);
        var allPolicies = await store.GetPoliciesAsync(ct);
        var matched = allPolicies.Where(p => p.ApprovedByActorId != Guid.Empty
            && !string.IsNullOrWhiteSpace(p.SourceReference) && p.EffectiveFrom <= now && (!p.EffectiveUntil.HasValue || p.EffectiveUntil > now)
            && RoutingPolicyApplicability.Matches(p, facts)).ToList();
        // A local/parcel-scoped rule must win over an overlapping broad district rule. Only compare
        // effective dates after retaining the most fact-specific policy set.
        var greatestSpecificity = matched.Count == 0 ? (int?)null : matched.Max(p => p.ApplicableFacts.Count);
        var mostSpecific = greatestSpecificity is null ? [] : matched.Where(p => p.ApplicableFacts.Count == greatestSpecificity).ToList();
        var newestEffectiveFrom = mostSpecific.Count == 0 ? (DateTime?)null : mostSpecific.Max(p => p.EffectiveFrom);
        var newest = newestEffectiveFrom is null ? [] : mostSpecific.Where(p => p.EffectiveFrom == newestEffectiveFrom).ToList();
        var applicable = newest.GroupBy(p => p.Identifier, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.OrderByDescending(p => p.Version, StringComparer.OrdinalIgnoreCase).First()).ToList();
        RoutingPolicyDto? policy = applicable.Count == 1 ? applicable[0] : null;
        if (policy is null)
        {
            // Only the wording differs from before: selection above is untouched. A single generic line used to
            // hide whether no approved policy exists or an approved one cannot be applied to these facts.
            if (applicable.Count > 1) missing.Add("Applicable routing rules are ambiguous; an approved selection is required.");
            else missing.AddRange(RoutingPolicyDiagnosis.Explain(allPolicies, facts, now));
        }
        if (policy?.ProjectRouting != null)
            try { ProjectWorkflowGraph.Build(policy, caseId.ToString("D") + ":" + leaseCase.CurrentVerifiedFactSnapshotId, facts); }
            catch (InvalidOperationException ex) { missing.Add(ex.Message); }
        // Activation binds the plan to the exact screening assessment it was generated from
        // (WorkflowExecutionService.MissingAsync compares inputFingerprint and assessment.assessmentId).
        // Read the real screening state and record it as it is. An assessment that does not exist is
        // never invented here: the keys are then absent and activation keeps failing its own gate,
        // "A current finalized C4 assessment and both completeness gates are required."
        CaseScreeningState? screeningState = policy is null || proposalAssessment is null || screening is null
            ? null : await screening.GetAsync(caseId, null, null, ct);
        string? inputBindings = null;
        if (policy is not null && proposalAssessment is not null)
        {
            var bindings = new Dictionary<string, object?>
            {
                ["snapshotId"] = leaseCase.CurrentVerifiedFactSnapshotId,
                ["proposalCompleteness"] = new { id = proposalAssessment.Id.Value, templateId = proposalAssessment.SourceBinding.TemplateId.Value,
                    proposalAssessment.SourceBinding.TemplateVersion, outcome = proposalAssessment.Outcome.ToString(), proposalAssessment.IsConfirmed,
                    sourceDocumentId = proposalAssessment.SourceBinding.ProposalDocumentId.Value,
                    sourceVersionId = proposalAssessment.SourceBinding.DocumentVersionId.Value,
                    templateDigest = proposalAssessment.TemplateSnapshot.DefinitionDigest },
                ["acceptedCorrectionSections"] = acceptedCorrectionSections.Order(StringComparer.OrdinalIgnoreCase).ToList(),
            };
            if (screeningState?.LatestAssessment is { } latest
                && latest.Assessment.ValueKind == JsonValueKind.Object
                && latest.Assessment.TryGetProperty("assessmentId", out var storedId)
                && storedId.TryGetGuid(out var assessmentId) && assessmentId != Guid.Empty)
            {
                bindings["inputFingerprint"] = latest.InputFingerprint;
                bindings["assessment"] = new { assessmentId, status = screeningState.Status };
            }
            // No else: a plan must never carry a screening claim it does not have. When no finalized
            // assessment exists these keys stay absent, which is the true state, and activation keeps
            // failing its own gate rather than being handed an invented binding.
            bindings["policy"] = policy;
            inputBindings = JsonSerializer.Serialize(bindings, CaseScreeningService.JsonOptions);
        }
        var binding = inputBindings is null ? null : Fingerprint(inputBindings);
        return (leaseCase, policy, binding, inputBindings, missing);
    }

    public async Task<WorkflowPlanningState> GenerateAsync(Guid caseId, GenerateWorkflowPlanRequest request,
        VerifiedAuthorityContext authority, CancellationToken ct)
    {
        var (leaseCase, policy, binding, inputBindings, missing) = await PrepareAsync(caseId, authority, ct);
        CheckVersion(leaseCase, request.VerifiedFactSnapshotId, request.ExpectedCaseRevision);
        if (missing.Count > 0 || policy is null || binding is null) throw new InvalidOperationException(string.Join(" ", missing));
        CheckPlan(leaseCase, request.ExpectedPlanId, request.ExpectedPlanRevision);
        if (leaseCase.CompletedWorkflow is not null) throw new InvalidOperationException("A completed workflow cannot be replaced through planning.");
        if (await store.HasExecutionAsync(caseId, ct)) throw new InvalidOperationException("An activated workflow requires its governed execution change process; planning cannot replace it.");
        // Execution/activation is a later slice. Never replace a plan that already has an execution record.
        var now = clock.GetUtcNow().UtcDateTime;
        var snapshot = await analyses.GetSnapshotByIdAsync(new(request.VerifiedFactSnapshotId), ct);
        var facts = FactVerificationMapper.ToDto(snapshot!).Entries.ToDictionary(e => e.FactCode, e => e.EffectiveValue.CanonicalValue);
        // The persisted plan schema retains this legacy non-null column. Guid.Empty explicitly means
        // that this proposal-only route has no separate supporting-document assessment.
        var plan = BuildPlan(caseId, request.VerifiedFactSnapshotId, Guid.Empty, policy, binding, now, facts);
        if (leaseCase.ActiveWorkflowPlan is null) leaseCase.SetInitialWorkflowPlan(plan);
        else leaseCase.ReviseWorkflowPlan(plan, authority.ToDomain(), request.RevisionReason ?? "");
        var old = (await store.GetPlansAsync(caseId, ct)).SingleOrDefault(p => p.Id == request.ExpectedPlanId);
        if (old is not null) await store.SaveAsync(caseId, old with { Status = "Superseded", Revision = leaseCase.WorkflowPlanHistory.Single(p => p.Id.Value == old.Id).Revision,
            RevisionReason = request.RevisionReason, SupersededBy = authority.ActorId, SupersededAt = now }, ct);
        await store.SaveAsync(caseId, ToDto(plan, binding, authority.ActorId, null, request.RevisionReason,
            policy.RequiredEvidence.Concat(ProjectWorkflowGraph.RuleEvidence(policy, facts)).Distinct(StringComparer.OrdinalIgnoreCase).ToList(), inputBindings!), ct);
        await unitOfWork.CommitAsync(ct);
        return await GetAsync(caseId, authority, ct);
    }

    public async Task<WorkflowPlanningState> ApproveAsync(Guid caseId, Guid planId, ApproveWorkflowPlanRequest request,
        VerifiedAuthorityContext authority, CancellationToken ct)
    {
        var state = await GetAsync(caseId, authority, ct);
        if (!state.Ready) throw new InvalidOperationException(string.Join(" ", state.MissingInputs));
        var leaseCase = (await cases.GetByIdAsync(new(caseId), ct))!;
        CheckVersion(leaseCase, request.VerifiedFactSnapshotId, request.ExpectedCaseRevision);
        CheckPlan(leaseCase, planId, request.ExpectedPlanRevision);
        leaseCase.ActiveWorkflowPlan!.ApprovePlan(authority.ActorId, clock.GetUtcNow().UtcDateTime, authority.ToDomain());
        leaseCase.EvaluateOverallReadiness();
        await store.SaveAsync(caseId, state.ActivePlan! with { Status = "Approved", Revision = leaseCase.ActiveWorkflowPlan.Revision,
            ApprovedAt = leaseCase.ActiveWorkflowPlan.ApprovedAt, ApprovedBy = authority.ActorId }, ct);
        await unitOfWork.CommitAsync(ct);
        return await GetAsync(caseId, authority, ct);
    }

    public static WorkflowPlan BuildPlan(Guid caseId, Guid snapshotId, Guid completenessId, RoutingPolicyDto policy,
        string binding, DateTime now, IReadOnlyDictionary<string, string>? verifiedFacts = null)
    {
        var config = new InstitutionalRoutingConfig(new(policy.Identifier, policy.Version), policy.StandardDays,
            policy.DivisionalDays, policy.CommissionerDays, policy.StandardCapability, policy.DivisionalCapability, policy.CommissionerCapability);
        if (policy.ProjectRouting != null)
            return new(new(Guid.NewGuid()), new(caseId), WorkflowPlanSource.RuleBased, new(snapshotId), new(completenessId),
                config.RuleSetReference, null, now, ProjectWorkflowGraph.Build(policy, caseId.ToString("D") + ":" + snapshotId,
                    verifiedFacts ?? throw new InvalidOperationException("Exact verified facts are required for project routing.")));
        var generated = InstitutionalRoutingEngine.GeneratePlanStages(policy.Institutions.Order(StringComparer.Ordinal).Select(i => new InstitutionCode(i)), policy.RequiresCommissionerApproval, config);
        // The existing engine creates random IDs; canonicalize identity without changing its routing decisions.
        var ids = generated.ToDictionary(s => s.Id, s => new WorkflowStageId(StableId(binding + ":" + s.StageCode.Value)));
        var stages = generated.Select(s => new WorkflowStage(ids[s.Id], s.StageCode, s.InstitutionCode, s.StageType,
            s.RequiredOfficerCapability, s.RoutingReasonCode, s.ReasonDescription, s.TargetDurationDays, s.IsFinalDecision, s.Prerequisites.Select(p => ids[p])));
        return new(new(Guid.NewGuid()), new(caseId), WorkflowPlanSource.RuleBased, new(snapshotId), new(completenessId),
            config.RuleSetReference, null, now, stages);
    }
    public static string Fingerprint(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    private static Guid StableId(string value) => new(SHA256.HashData(Encoding.UTF8.GetBytes(value)).AsSpan(0,16));
    private static void CheckVersion(LeaseCase leaseCase, Guid snapshot, int revision)
    {
        if (leaseCase.Revision != revision) throw new LeaseCaseConcurrencyException(leaseCase.Id.Value, revision, leaseCase.Revision);
        if (snapshot == Guid.Empty || snapshot != leaseCase.CurrentVerifiedFactSnapshotId) throw new InvalidOperationException("The requested verified snapshot is not current.");
    }
    private static void CheckPlan(LeaseCase leaseCase, Guid? id, int? revision)
    {
        if (leaseCase.ActiveWorkflowPlan?.Id.Value != id || leaseCase.ActiveWorkflowPlan?.Revision != revision)
            throw new InvalidOperationException("The workflow plan or revision is outdated. Reload before changing it.");
    }
    private static WorkflowPlanDto ToDto(WorkflowPlan plan, string binding, Guid actor, Guid? approver, string? reason, IReadOnlyList<string> evidence, string inputs) =>
        new(plan.Id.Value, plan.Revision, plan.Status.ToString(), plan.VerifiedFactSnapshotId.Value, plan.RuleSetReference.Identifier,
            plan.RuleSetReference.Version, binding, actor, approver, plan.CreatedAt, plan.ApprovedAt, reason, evidence,
            plan.Stages.Select(s => new PlanStageDto(s.Id.Value, s.StageCode.Value, s.InstitutionCode.Value, s.RequiredOfficerCapability,
                s.StageType.ToString(), s.Prerequisites.Select(p => p.Value).ToList(), s.TargetDurationDays, s.ReasonDescription)).ToList(), inputs);
}
