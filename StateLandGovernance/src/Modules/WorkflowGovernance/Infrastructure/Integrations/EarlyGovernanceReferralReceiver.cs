namespace StateLandGovernance.WorkflowGovernance.Infrastructure.Integrations;

using Microsoft.EntityFrameworkCore;
using StateLandGovernance.GovernanceIntelligence.Application.Interfaces;
using StateLandGovernance.WorkflowGovernance.Application.Interfaces;
using StateLandGovernance.WorkflowGovernance.Domain.Exceptions;
using StateLandGovernance.WorkflowGovernance.Domain.WorkflowExecution;

/// <summary>
/// The Component 3 side of the C4 early-governance referral handoff. Development assumption, pending owner confirmation: a referral from C4
/// puts the case into Commissioner review, once per correlation id, and records who referred it and why. It does not decide anything.
/// The workflow run is the C3 workflow execution of the case. Registered in C3 DI without any change to C4 code.
/// Audit trail: a domain event is raised and an immutable referral record is stored inside the execution state. There is no separate
/// append-only audit table yet.
/// </summary>
public sealed class EarlyGovernanceReferralReceiver(IWorkflowExecutionStore executions, IWorkflowGovernanceUnitOfWork unit, TimeProvider clock)
    : IEarlyGovernanceReferralHandoff
{
    public const string ReferrerPrefix = "system:governance-intelligence:referral:";
    public const string NoActiveExecutionCode = "no_active_execution_evaluated_at_activation";
    public const string RouteRunId = "c3-match:workflow-run-id";
    public const string RouteCase = "c3-match:case-id";

    public async Task<EarlyGovernanceReferralHandoffResult> SendAsync(EarlyGovernanceReferralHandoffRequest request, CancellationToken cancellationToken = default)
    {
        if (request.CorrelationId == Guid.Empty || request.WorkflowRunId == Guid.Empty || string.IsNullOrWhiteSpace(request.Reason) ||
            !Guid.TryParse(request.CaseId, out var caseId))
            return new(EarlyGovernanceReferralHandoffOutcome.Rejected, FailureCode: "invalid_request");

        // Matching, in order: (1) the C4 WorkflowRunId is this case's C3 execution id; (2) otherwise the case's own execution, because C4's callers
        // today send a generated or fixture id (development assumption, pending owner confirmation). With no execution nothing is invented:
        // the referral is not confirmed, and the case's C4 result is evaluated when the execution is activated.
        var execution = await executions.GetAsync(caseId, cancellationToken);
        if (execution is null) return new(EarlyGovernanceReferralHandoffOutcome.WorkflowRunNotFound, FailureCode: NoActiveExecutionCode);
        var route = execution.Id.Value == request.WorkflowRunId ? RouteRunId : RouteCase;

        // The same correlation is never processed twice, even if the case has since been released or completed.
        if (execution.HasReferralWithCorrelation(request.CorrelationId))
            return new(EarlyGovernanceReferralHandoffOutcome.AlreadyProcessed, execution.CommissionerReview!.ProcessReference);
        if (execution.Status == WorkflowExecutionStatus.Completed)
            return new(EarlyGovernanceReferralHandoffOutcome.WorkflowRunAlreadyEnded, FailureCode: "execution_completed");

        try
        {
            var review = execution.ReferToCommissionerReview(CommissionerReferralSources.EarlyGovernanceReferral,
                ReferrerPrefix + request.ReferralId.ToString("D"), request.CorrelationId, null, request.ReasonCode, request.Reason,
                request.EvidenceReferences.Append(route).ToList(), clock.GetUtcNow().UtcDateTime);
            await executions.SaveAsync(execution, cancellationToken);
            await unit.CommitAsync(cancellationToken);
            return new(EarlyGovernanceReferralHandoffOutcome.Acknowledged, review.ProcessReference);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new(EarlyGovernanceReferralHandoffOutcome.TemporarilyUnavailable, FailureCode: "concurrent_update_retry_with_same_correlation");
        }
        catch (InvalidWorkflowExecutionException)
        {
            return new(EarlyGovernanceReferralHandoffOutcome.Rejected, FailureCode: "referral_not_accepted");
        }
    }
}
