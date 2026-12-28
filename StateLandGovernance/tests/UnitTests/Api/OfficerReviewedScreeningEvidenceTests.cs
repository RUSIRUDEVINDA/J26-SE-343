using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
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
        Assert.Null(context.BoundCaseId);
        Assert.Null(context.BoundParcelId);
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

    [Theory]
    [InlineData(HttpStatusCode.OK, "null", 409)]
    [InlineData(HttpStatusCode.OK, "other", 409)]
    [InlineData(HttpStatusCode.Forbidden, "null", 403)]
    [InlineData(HttpStatusCode.NotFound, "null", 503)]
    [InlineData(HttpStatusCode.OK, "same", 200)]
    public async Task A_review_is_saved_only_for_the_confirmed_parcel(HttpStatusCode link, string active, int expected)
    {
        var caseId = Guid.NewGuid();
        var parcelId = Guid.NewGuid();
        var body = active == "null" ? "{\"active\":null}"
            : $"{{\"active\":{{\"parcelId\":\"{(active == "same" ? parcelId : Guid.NewGuid()):D}\"}}}}";
        var store = new RecordingStore();
        var services = new ServiceCollection()
            .AddSingleton<ICaseEvidenceReviewStore>(store)
            .AddSingleton<IHttpClientFactory>(new StubFactory(link, body))
            .BuildServiceProvider();
        var claims = new[] { new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")),
            new Claim("authority_case_id", caseId.ToString("D")), new Claim("capability", "CaseWorkspaceReviewer") };
        var controller = new CaseEvidenceReviewController(services)
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) } }
        };
        var no = new EvidenceAnswer(false, "Register checked");
        var input = new CaseEvidenceReviewInput(0, no, no, no, no, no,
            new EvidenceList<ScreeningComplaintEvidenceDto>(true, [], "Complaint file"),
            new EvidenceList<C1AdjacentLeaseEvidenceDto>(true, [], "Lease register"),
            new EvidenceList<C1SpatialConstraintItemDto>(true, [], "Survey plan"));

        var result = await controller.Post(caseId, parcelId, input, default);

        Assert.Equal(expected, (result as IStatusCodeActionResult)!.StatusCode);
        Assert.Equal(expected == 200 ? 1 : 0, store.Saved);
    }

    private sealed class RecordingStore : ICaseEvidenceReviewStore
    {
        public int Saved;
        public Task<CaseEvidenceReview?> ReadLatestAsync(Guid caseId, Guid parcelId, CancellationToken ct) => Task.FromResult<CaseEvidenceReview?>(null);
        public Task<CaseEvidenceReview> AppendAsync(Guid caseId, Guid parcelId, Guid reviewerActorId, CaseEvidenceReviewInput input, CancellationToken ct)
        {
            Saved++;
            return Task.FromResult(new CaseEvidenceReview(Guid.NewGuid(), caseId, parcelId, 1, reviewerActorId, DateTimeOffset.UnixEpoch, input, new string('a', 64)));
        }
    }

    private sealed class StubFactory(HttpStatusCode status, string body) : HttpMessageHandler, IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") });
    }
}
