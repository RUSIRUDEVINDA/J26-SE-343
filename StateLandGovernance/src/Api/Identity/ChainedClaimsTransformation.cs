using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;

namespace StateLandGovernance.Api.Identity;

public sealed class ChainedClaimsTransformation(IEnumerable<IClaimsTransformation> transformers) : IClaimsTransformation
{
    public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        foreach (var transformer in transformers)
            principal = await transformer.TransformAsync(principal);
        return principal;
    }
}