namespace StateLandGovernance.UnitTests.WorkflowGovernance.Application;

using System.Security.Claims;
using StateLandGovernance.WorkflowGovernance.Presentation.Security;
using Xunit;

/// <summary>Stage Q: the cross-case inboxes. Synthetic principals only.</summary>
public sealed class InboxAccessTests
{
    private static ClaimsPrincipal User(string? role, params string[] institutions)
    {
        var claims = new List<Claim>();
        if (role is not null) claims.Add(new Claim(ClaimTypes.Role, role));
        claims.AddRange(institutions.Select(i => new Claim("institution", i)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    [Theory] [InlineData("DS")] [InlineData("PROVINCIAL_LC")] [InlineData("COMMISSIONER")] [InlineData("DEVELOPMENT_EXTERNAL")]
    public void An_officer_with_an_institution_claim_may_open_the_inbox_without_a_case_route(string institution) =>
        Assert.True(InboxAccess.Allowed(User("Officer", institution)));

    [Fact] public void An_officer_without_an_institution_is_refused() => Assert.False(InboxAccess.Allowed(User("Officer")));
    [Fact] public void An_applicant_with_an_institution_claim_is_refused() => Assert.False(InboxAccess.Allowed(User("Applicant", "DS")));
    [Fact] public void An_anonymous_caller_is_refused() => Assert.False(InboxAccess.Allowed(new ClaimsPrincipal(new ClaimsIdentity())));
    [Fact] public void A_blank_institution_claim_does_not_count() => Assert.False(InboxAccess.Allowed(User("Officer", "  ")));
    [Fact] public void Institutions_are_distinct_and_trimmed_of_blanks() =>
        Assert.Equal(["DS", "LCGD"], InboxAccess.Institutions(User("Officer", "DS", "DS", "", "LCGD")));
}
