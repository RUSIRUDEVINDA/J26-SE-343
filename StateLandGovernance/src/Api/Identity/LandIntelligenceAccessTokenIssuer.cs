using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using StateLandGovernance.Identity.Domain;
using StateLandGovernance.Identity.Services;
using StateLandGovernance.LandIntelligence.Application.Security;
using StateLandGovernance.LandIntelligence.Presentation.Security;

namespace StateLandGovernance.Api.Identity;

/// <summary>
/// Builds the access token through C1's existing token service (unchanged), exactly like the current development
/// sign-in does, then re-signs it with the short identity lifetime and an <c>identity_session</c> claim.
/// Only identity is in the token: capabilities, institution and case scope are still derived server-side per request.
/// </summary>
public sealed class LandIntelligenceAccessTokenIssuer(
    LandIntelligenceJwtTokenService tokens, IOptions<IdentityOptions> options) : IAccessTokenIssuer
{
    public const string SessionClaim = "identity_session";

    public AccessToken Issue(UserAccount user, Guid familyId, DateTimeOffset now, TimeSpan lifetime)
    {
        var roles = new List<string> { user.Role };
        if (options.Value.IssueLandIntelligenceRoles)
            roles.Add(user.Role == IdentityRoles.Officer ? LandIntelligenceAuth.Roles.Officer : LandIntelligenceAuth.Roles.Applicant);

        var source = new JwtSecurityTokenHandler().ReadJwtToken(tokens.CreateAccessToken(user.Id, roles));
        var claims = source.Claims
            .Where(c => c.Type is not ("exp" or "nbf" or "iss" or "aud" or "jti"))
            .ToList();
        claims.Add(new Claim(SessionClaim, familyId.ToString("D")));
        claims.Add(new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("D")));

        var expires = now + lifetime;
        var jwt = new JwtSecurityToken(
            source.Issuer, source.Audiences.Single(), claims, now.UtcDateTime, expires.UtcDateTime,
            new SigningCredentials(tokens.CreateValidationParameters().IssuerSigningKey, SecurityAlgorithms.HmacSha256));
        return new AccessToken(new JwtSecurityTokenHandler().WriteToken(jwt), expires);
    }
}
