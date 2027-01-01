using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using StateLandGovernance.Api.Identity;
using StateLandGovernance.Identity.Domain;
using StateLandGovernance.Identity.Persistence;
using StateLandGovernance.Identity.Services;
using StateLandGovernance.LandIntelligence.Application.Security;
using Microsoft.EntityFrameworkCore;

namespace StateLandGovernance.Api.Identity;

/// <summary>Loads platform permissions and maps Land Intelligence module roles for identity sessions.</summary>
public sealed class PlatformPermissionClaimsTransformation(
    PermissionService permissions,
    AuthDbContext db) : IClaimsTransformation
{
    public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity is not ClaimsIdentity { IsAuthenticated: true } identity) return principal;
        if (principal.FindFirstValue(LandIntelligenceAccessTokenIssuer.SessionClaim) == null) return principal;

        var subject = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        if (!Guid.TryParse(subject, out var userId)) return principal;

        foreach (var claim in identity.Claims.Where(c => c.Type is "permission").ToArray())
            identity.RemoveClaim(claim);

        var active = await permissions.GetActivePermissionsAsync(userId);
        foreach (var permission in active)
            identity.AddClaim(new Claim("permission", permission));

        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId);
        if (user?.InstitutionCode is { Length: > 0 } institution &&
            !principal.HasClaim(c => c.Type == "institution"))
        {
            identity.AddClaim(new Claim("institution", institution));
        }

        AddLandIntelligenceRole(identity, active);
        return principal;
    }

    private static void AddLandIntelligenceRole(ClaimsIdentity identity, IReadOnlyList<string> active)
    {
        var hasAdmin = active.Contains(PlatformPermissions.Admin);
        void EnsureRole(string role)
        {
            if (!identity.HasClaim(identity.RoleClaimType, role))
                identity.AddClaim(new Claim(identity.RoleClaimType, role));
        }

        if (hasAdmin ||
            active.Contains(PlatformPermissions.LandIntelligenceApplicant) ||
            identity.HasClaim(identity.RoleClaimType, IdentityRoles.Applicant))
            EnsureRole(LandIntelligenceAuth.Roles.Applicant);

        if (hasAdmin ||
            active.Contains(PlatformPermissions.LandIntelligenceOfficerVerify) ||
            active.Contains(PlatformPermissions.LandIntelligenceOfficerValuation) ||
            active.Contains(PlatformPermissions.LandIntelligenceOfficerLookup))
            EnsureRole(LandIntelligenceAuth.Roles.Officer);

        if (hasAdmin || active.Contains(PlatformPermissions.LandIntelligenceAuthorityDecide))
            EnsureRole(LandIntelligenceAuth.Roles.Authority);
    }
}