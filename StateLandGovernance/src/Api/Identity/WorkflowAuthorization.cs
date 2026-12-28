using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using StateLandGovernance.Identity.Services;

namespace StateLandGovernance.Api.Identity;

/// <summary>Named authorization policies referenced by the WorkflowGovernance controllers.
/// They are defence in depth IN FRONT of the in-handler checks (IsOfficer, ExecutionAuthority, InstitutionActor,
/// owner checks), which stay as they are. The policies are enforced only when Identity:Mode = Standard.
/// In Legacy and Dual they succeed for everyone, so the existing dev tokens and the Development-only
/// X-Actor-* loopback fallback behave exactly as before.</summary>
public static class WorkflowPolicies
{
    public const string Authenticated = "WorkflowGovernance.Authenticated";
    public const string Officer = "WorkflowGovernance.Officer";
    public const string Institution = "WorkflowGovernance.Institution";
    public const string Applicant = "WorkflowGovernance.Applicant";
    /// <summary>Officer roles only. The assignment to the specific case is checked inside the parcel-link service.</summary>
    public const string AssignedOfficer = "WorkflowGovernance.AssignedOfficer";

    public static readonly string[] OfficerRoles = ["Officer", "ComplianceOfficer", "LandOfficer"];

    public static IServiceCollection AddWorkflowGovernancePolicies(this IServiceCollection services)
    {
        services.AddSingleton<IAuthorizationHandler, WorkflowAccessHandler>();
        services.AddAuthorizationCore(o =>
        {
            foreach (var (name, kind) in new[]
            {
                (Authenticated, WorkflowAccess.Authenticated), (Officer, WorkflowAccess.Officer),
                (Institution, WorkflowAccess.Institution), (Applicant, WorkflowAccess.Applicant),
                (AssignedOfficer, WorkflowAccess.AssignedOfficer),
            })
                o.AddPolicy(name, p => p.AddRequirements(new WorkflowAccessRequirement(kind)));
        });
        return services;
    }
}

public enum WorkflowAccess { Authenticated, Officer, Institution, Applicant, AssignedOfficer }

public sealed record WorkflowAccessRequirement(WorkflowAccess Kind) : IAuthorizationRequirement;

public sealed class WorkflowAccessHandler(IOptions<IdentityOptions> options)
    : AuthorizationHandler<WorkflowAccessRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, WorkflowAccessRequirement requirement)
    {
        // Legacy and Dual: unchanged behaviour. The in-handler checks remain the only gate.
        if (options.Value.Mode != IdentityMode.Standard) { context.Succeed(requirement); return Task.CompletedTask; }

        var user = context.User;
        if (user.Identity?.IsAuthenticated != true) return Task.CompletedTask;
        var ok = requirement.Kind switch
        {
            WorkflowAccess.Authenticated => true,
            WorkflowAccess.Officer => WorkflowPolicies.OfficerRoles.Any(user.IsInRole),
            WorkflowAccess.AssignedOfficer => WorkflowPolicies.OfficerRoles.Any(user.IsInRole),
            WorkflowAccess.Institution => !string.IsNullOrWhiteSpace(user.FindFirst("institution")?.Value),
            WorkflowAccess.Applicant => user.IsInRole("Applicant"),
            _ => false,
        };
        if (ok) context.Succeed(requirement);
        return Task.CompletedTask;
    }
}
