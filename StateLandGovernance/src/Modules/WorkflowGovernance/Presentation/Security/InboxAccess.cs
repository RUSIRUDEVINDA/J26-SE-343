namespace StateLandGovernance.WorkflowGovernance.Presentation.Security;

using System.Security.Claims;

/// <summary>Who may open the cross-case inboxes (institution-inbox, institution-documents).
/// Cause of the 403 seen on 2026-12-28: these endpoints called CasesController.IsOfficer(), whose rule "a caller with an institution claim
/// needs a case-scoped CaseWorkspaceReviewer grant" can never hold on a route without a caseId, so every institution account was refused,
/// while an account without an institution claim passed IsOfficer() and was then refused by the empty-institution check.
/// The inboxes are already limited to the caller's own institution(s) by the service, so an officer role plus at least one institution
/// claim is the right gate; the full case workspace gate stays on the case routes.</summary>
public static class InboxAccess
{
    private static readonly string[] OfficerRoles = ["Officer", "ComplianceOfficer", "LandOfficer"];

    public static string[] Institutions(ClaimsPrincipal? user) => user is null ? [] :
        user.FindAll("institution").Select(c => c.Value).Where(v => !string.IsNullOrWhiteSpace(v)).Distinct().ToArray();

    public static bool Allowed(ClaimsPrincipal? user) =>
        user?.Identity?.IsAuthenticated == true
        && OfficerRoles.Any(r => user.IsInRole(r) || user.HasClaim(ClaimTypes.Role, r))
        && Institutions(user).Length > 0;
}
