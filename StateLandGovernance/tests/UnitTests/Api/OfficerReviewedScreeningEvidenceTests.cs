using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using StateLandGovernance.Api.Controllers;
using StateLandGovernance.Api.Security;
using StateLandGovernance.GovernanceIntelligence.Application.OfficerFlows;
using StateLandGovernance.GovernanceIntelligence.Application.Screening.Contracts;
using StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Integrations;
using Xunit;

namespace StateLandGovernance.UnitTests.Api;

public class OfficerReviewedScreeningEvidenceTests
{
    [Fact]
    public void A_complete_review_becomes_evidence_with_every_answer_and_the_component_1_findings()
    {
        var no = new EvidenceAnswer(false, "Register checked");
        var input = new CaseEvidenceReviewInput(0, new(true, "Court file"), no, no, no, no,
            new EvidenceList<ScreeningComplaintEvidenceDto>(true, [], "Complaint file"),
            new EvidenceList<C1AdjacentLeaseEvidenceDto>(true, [], "Lease register"),
            new EvidenceList<C1SpatialConstraintItemDto>(true, [], "Survey plan"));
        var review = new CaseEvidenceReview(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 2, Guid.NewGuid(), DateTimeOffset.UnixEpoch, input, new string('a', 64));

        var context = OfficerReviewedScreeningEvidence.Build(review, new C1ParcelFindings(true, []));

        var governance = JsonSerializer.Deserialize<GovernanceEvidence>(context.GovernanceJson!, CaseScreeningService.JsonOptions)!;
        var spatial = JsonSerializer.Deserialize<SpatialReviewEvidence>(context.SpatialReviewJson!, CaseScreeningService.JsonOptions)!;
        Assert.True(governance.VerifiedLegalDisputeFlag);
        Assert.False(governance.UnauthorizedOccupationFlag);
        Assert.True(spatial.HasOverlappingParcels);
        Assert.Empty(context.MissingInputs);
        Assert.Equal(review.CaseId, context.BoundCaseId);
        Assert.Contains("revision 2", governance.SourceReference);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("other-case", "CaseWorkspaceReviewer")]
    [InlineData("this-case", "SomethingElse")]
    public async Task Only_the_assigned_officer_reaches_a_review(string? scope, string? capability)
    {
        var caseId = Guid.NewGuid();
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")) };
        if (scope != null) claims.Add(new("authority_case_id", (scope == "this-case" ? caseId : Guid.NewGuid()).ToString("D")));
        if (capability != null) claims.Add(new("capability", capability));
        var controller = new CaseEvidenceReviewController(new ServiceCollection().BuildServiceProvider())
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) } }
        };

        var result = await controller.Get(caseId, Guid.NewGuid(), default);

        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<StatusCodeResult>(result).StatusCode);
    }
}
