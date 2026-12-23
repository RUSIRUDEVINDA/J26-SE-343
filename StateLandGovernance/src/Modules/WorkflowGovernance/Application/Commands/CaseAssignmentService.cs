namespace StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Application.Interfaces;

/// <summary>Intake responsibility only; never verifies facts or approves an application.</summary>
public sealed class CaseAssignmentService(ICaseAssignmentStore store, IIntakeAssignmentDirectory directory)
{
    public static readonly string[] ProposalReviewCapabilities = ["CaseWorkspaceReviewer", "FactVerifier",
        "FactSnapshotPublisher", "ProposalReviewer", "ClassificationReviewer", "HumanEvidenceReviewer",
        "WorkflowPlanner",
        // Development flow: the responsible DS reviewer also approves and activates the generated plan.
        // Kept as two separate strings so either can be withdrawn without touching the other once a
        // Commissioner approval stage exists. WorkflowAssignmentClaimsTransformation intersects a
        // persisted grant against this array, so a capability absent here never reaches a token.
        "WorkflowPlanApprover",
        "WorkflowExecutor"];
    /// <summary>
    /// Development-only extra capability for the responsible DS reviewer: lets the DS configure which role documents the
    /// case needs, so the fulfillment catalogue is not stuck at "Configuration still needed" in local demos.
    /// Granted only when the local development sign-in is on and the assignment already carries the reviewer capability;
    /// it is never part of <see cref="ProposalReviewCapabilities"/> and never granted in any other mode.
    /// </summary>
    public static IReadOnlyList<string> DevelopmentOnlyCapabilities(bool localDevelopmentSignInOn, IEnumerable<string> granted) =>
        localDevelopmentSignInOn && granted.Contains("CaseWorkspaceReviewer") ? ["FulfillmentConfigurator"] : [];

    public static IntakeJurisdictionPolicy? ResolveJurisdiction(IEnumerable<IntakeJurisdictionPolicy> policies,
        string? declaredJurisdiction, DateTimeOffset intakeTime)
    {
        if (string.IsNullOrWhiteSpace(declaredJurisdiction)) return null;
        var applicable = policies.Where(x => x.JurisdictionCode == declaredJurisdiction &&
            x.EffectiveFrom <= intakeTime && (x.EffectiveUntil == null || x.EffectiveUntil > intakeTime)).ToArray();
        return applicable.Length == 1 ? applicable[0] : null;
    }
    public static bool IsActive(CaseReviewerGrant? grant, DateTimeOffset now) => grant != null &&
        grant.RevokedAt == null && grant.ValidFrom <= now && grant.ValidUntil > now;
    public IntakeCoordinatorScope RequireCoordinator(Guid actor)
    {
        var scope = directory.Coordinator(actor);
        if (scope == null || scope.ExpiresAt <= DateTimeOffset.UtcNow || string.IsNullOrWhiteSpace(scope.SourceReference))
            throw new UnauthorizedAccessException("An active intake coordinator office assignment is required.");
        return scope;
    }
    public async Task<CaseAssignmentState> AssignDirectAtIntakeAsync(Guid caseId, Guid documentId, CancellationToken ct)
    {
        var reviewer = directory.DirectIntakeReviewer
            ?? throw new InvalidOperationException("A direct DS intake reviewer is not configured.");
        var state = await store.EnsureAsync(caseId, ct);
        var now = DateTimeOffset.UtcNow;
        if (IsActive(state.Active, now)) return state;
        if (state.OfficeCode != null && state.OfficeCode != reviewer.OfficeCode)
            throw new InvalidOperationException("The configured direct reviewer does not belong to the responsible DS office.");
        if (!await store.DocumentBelongsAsync(caseId, documentId, ct))
            throw new ArgumentException("The proposal document does not belong to this case.");

        var history = state.History.ToList();
        if (state.Active is { } prior)
            history.Add(prior with { RevokedAt = now, RevokedBy = Guid.Empty, RevocationReason = "Replaced by automatic DS intake routing." });
        var grant = new CaseReviewerGrant(Guid.NewGuid(), reviewer.ActorId, reviewer.OfficeCode, documentId,
            ProposalReviewCapabilities.ToArray(), Guid.Empty, "Automatically routed to the responsible DS reviewer at applicant intake.",
            now, now, now.AddYears(1));
        return await store.SaveAsync(state with { Revision = state.Revision + 1, OfficeCode = reviewer.OfficeCode,
            RoutingState = "DirectDsIntake", Active = grant, History = history }, state.Revision, ct);
    }
    public async Task EnsureDirectAssignmentsForReviewerAsync(Guid actorId, CancellationToken ct)
    {
        var reviewer = directory.DirectIntakeReviewer;
        if (reviewer == null || reviewer.ActorId != actorId) return;
        var cases = await store.ListAsync(null, null, reviewer.OfficeCode, true, ct);
        foreach (var item in cases.Where(x => !IsActive(x.Assignment.Active, DateTimeOffset.UtcNow) && x.DocumentIds.Length > 0))
            await AssignDirectAtIntakeAsync(item.CaseId, item.DocumentIds[0], ct);
    }
    public async Task<CaseAssignmentState> ChangeAsync(Guid coordinator, Guid caseId, int expectedRevision,
        Guid? reviewerId, string officeCode, Guid documentId, string reason, DateTimeOffset validUntil, CancellationToken ct)
    {
        var scope = RequireCoordinator(coordinator);
        var state = await store.EnsureAsync(caseId, ct);
        if (state.Revision != expectedRevision) throw new InvalidOperationException("Assignment changed. Refresh before assigning.");
        if (state.OfficeCode == null ? !scope.CanManageUnassigned : state.OfficeCode != scope.OfficeCode)
            throw new UnauthorizedAccessException("This intake belongs to another office.");
        if (officeCode != scope.OfficeCode) throw new UnauthorizedAccessException("Only the coordinator's own office may be assigned.");
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 2000) throw new ArgumentException("A reason (maximum 2000 characters) is required.");
        var now = DateTimeOffset.UtcNow;
        CaseReviewerGrant? next = null;
        if (reviewerId != null)
        {
            if (reviewerId == coordinator)
                throw new UnauthorizedAccessException("A Senior DS officer must select a different eligible DS officer; self-assignment is not permitted.");
            if (!directory.Reviewers.Any(x => x.ActorId == reviewerId && x.OfficeCode == officeCode))
                throw new UnauthorizedAccessException("Reviewer is not eligible for this office.");
            if (!await store.DocumentBelongsAsync(caseId, documentId, ct)) throw new ArgumentException("Select a document belonging to this case.");
            if (validUntil <= now || validUntil > scope.ExpiresAt || validUntil > now.AddYears(1))
                throw new ArgumentException("Validity must be in the future and within the coordinator's authority (maximum one year).");
            next = new(Guid.NewGuid(), reviewerId.Value, officeCode, documentId, ProposalReviewCapabilities.ToArray(),
                coordinator, reason.Trim(), now, now, validUntil);
        }
        var history = state.History.ToList();
        if (state.Active is { } prior) history.Add(prior with { RevokedAt = now, RevokedBy = coordinator, RevocationReason = reason.Trim() });
        return await store.SaveAsync(state with { Revision = state.Revision + 1, OfficeCode = officeCode,
            Active = next, History = history }, expectedRevision, ct);
    }
}
