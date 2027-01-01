namespace StateLandGovernance.UnitTests.WorkflowGovernance.Application;

using System.Text.Json;
using Microsoft.Extensions.Options;
using StateLandGovernance.GovernanceIntelligence.Application.Screening.Contracts;
using StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;
using StateLandGovernance.WorkflowGovernance.Application.Interfaces;
using StateLandGovernance.WorkflowGovernance.Application.Screening;
using StateLandGovernance.WorkflowGovernance.Domain.ParcelLinks;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Integrations;
using Xunit;

/// <summary>The second parcel-link state, "C1 has no parcel for this proposal" (development assumption, pending owner confirmation), and the
/// C4 placeholders C3 no longer treats as missing input. Synthetic values; no database, no network.</summary>
public sealed class NotCoveredByC1Tests
{
    private static readonly DateTime Now = new(2026, 12, 28, 9, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Officer = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid Snapshot1 = Guid.Parse("51111111-1111-4111-8111-111111111111");
    private static readonly Guid Snapshot2 = Guid.Parse("52222222-2222-4222-8222-222222222222");
    private static readonly Guid ParcelA = Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa");
    private const string Why = "C1 has no cadastral record for this site yet.";

    // ---- domain -----------------------------------------------------------------------------------------------
    [Fact]
    public void Declaring_creates_one_active_NotCoveredByC1_state_bound_to_the_snapshot_with_an_audit_event()
    {
        var caseId = Guid.NewGuid(); var h = new CaseParcelLinkHistory(caseId, []);
        var change = h.DeclareNotCovered(Snapshot1, Officer, $"  {Why}  ", 0, Now)!;
        Assert.Equal(CaseParcelLink.NotCoveredByC1, change.NewLink!.Source);
        Assert.True(change.NewLink.IsNotCovered); Assert.Equal(Snapshot1, change.NewLink.BoundSnapshotId); Assert.Null(change.NewLink.C1ParcelId);
        Assert.Equal(Why, change.NewLink.Reason);
        Assert.Equal(ParcelLinkEventTypes.NotCoveredDeclared, change.Event.EventType); Assert.Equal(Officer, change.Event.ActorId);
        Assert.Equal(1, h.Links.Count(x => x.IsActive));
    }

    [Theory] [InlineData(null)] [InlineData("")] [InlineData("   ")] [InlineData("too short")]
    public void A_short_or_missing_reason_is_refused(string? reason) =>
        Assert.Throws<ParcelLinkValidationException>(() => new CaseParcelLinkHistory(Guid.NewGuid(), []).DeclareNotCovered(Snapshot1, Officer, reason, 0, Now));

    [Fact]
    public void Declaring_again_for_the_same_facts_changes_nothing()
    {
        var h = new CaseParcelLinkHistory(Guid.NewGuid(), []); Assert.NotNull(h.DeclareNotCovered(Snapshot1, Officer, Why, 0, Now));
        Assert.Null(h.DeclareNotCovered(Snapshot1, Officer, Why, h.Revision, Now));
        Assert.Equal(1, h.Revision);
    }

    [Fact]
    public void Declaring_for_changed_facts_replaces_the_older_declaration_and_there_is_still_only_one_active_state()
    {
        var h = new CaseParcelLinkHistory(Guid.NewGuid(), []); h.DeclareNotCovered(Snapshot1, Officer, Why, 0, Now);
        var second = h.DeclareNotCovered(Snapshot2, Officer, Why + " Again.", 1, Now.AddMinutes(1))!;
        Assert.NotNull(second.RevokedLink); Assert.Equal(1, h.Links.Count(x => x.IsActive)); Assert.Equal(Snapshot2, h.Active!.BoundSnapshotId);
    }

    [Fact]
    public void Declaring_not_covered_revokes_a_confirmed_parcel_and_the_event_names_the_parcel_it_replaced()
    {
        var h = new CaseParcelLinkHistory(Guid.NewGuid(), []); h.Confirm(ParcelA, Officer, "deed", 0, Now);
        var change = h.DeclareNotCovered(Snapshot1, Officer, Why, 1, Now.AddMinutes(1))!;
        Assert.Equal(ParcelA, change.RevokedLink!.ParcelId); Assert.Equal(ParcelA, change.Event.PreviousParcelId);
        Assert.True(h.Active!.IsNotCovered); Assert.Equal(1, h.Links.Count(x => x.IsActive));
    }

    [Fact]
    public void Confirming_a_parcel_revokes_a_declaration_and_never_reports_the_snapshot_as_the_previous_parcel()
    {
        var h = new CaseParcelLinkHistory(Guid.NewGuid(), []); h.DeclareNotCovered(Snapshot1, Officer, Why, 0, Now);
        var change = h.Confirm(ParcelA, Officer, "deed found", 1, Now.AddMinutes(1));
        Assert.True(change.RevokedLink!.IsNotCovered); Assert.Null(change.Event.PreviousParcelId); Assert.Equal(ParcelA, h.Active!.ParcelId);
        Assert.False(h.Active.IsNotCovered); Assert.Equal(1, h.Links.Count(x => x.IsActive));
    }

    [Fact]
    public void A_stale_revision_is_a_conflict_and_a_declaration_is_never_a_confirmed_parcel()
    {
        var h = new CaseParcelLinkHistory(Guid.NewGuid(), []); h.Confirm(ParcelA, Officer, "deed", 0, Now);
        Assert.Throws<ParcelLinkConflictException>(() => h.DeclareNotCovered(Snapshot1, Officer, Why, 0, Now));
    }

    [Fact]
    public void State_is_None_ParcelConfirmed_NotCovered_or_NotCoveredStale()
    {
        var caseId = Guid.NewGuid();
        Assert.Equal(ParcelLinkStates.None, CaseParcelLinkService.StateOf(null, Snapshot1));
        var confirmed = new CaseParcelLink(Guid.NewGuid(), caseId, ParcelA, Officer, Now, "deed", CaseParcelLink.OfficerConfirmed, null, 1);
        Assert.Equal(ParcelLinkStates.ParcelConfirmed, CaseParcelLinkService.StateOf(confirmed, Snapshot1));
        var declared = new CaseParcelLink(Guid.NewGuid(), caseId, Snapshot1, Officer, Now, Why, CaseParcelLink.NotCoveredByC1, null, 1);
        Assert.Equal(ParcelLinkStates.NotCoveredByC1, CaseParcelLinkService.StateOf(declared, Snapshot1));
        Assert.Equal(ParcelLinkStates.NotCoveredStale, CaseParcelLinkService.StateOf(declared, Snapshot2));
        Assert.Equal(ParcelLinkStates.NotCoveredStale, CaseParcelLinkService.StateOf(declared, null));
    }

    // ---- screening --------------------------------------------------------------------------------------------
    private sealed class NoNetwork : HttpMessageHandler
    {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) { Calls++; throw new HttpRequestException("C1 must not be called"); }
    }
    private sealed class Evidence(Guid caseId) : IScreeningEvidenceProvider
    {
        public Task<ScreeningEvidenceContext> ReadAsync(Guid c, Guid? p, CancellationToken ct) => Task.FromResult(new ScreeningEvidenceContext("EV:1", "{}", "{}", [], caseId, null));
    }
    private static CaseScreeningSource NotCoveredSource(bool declared = true)
    {
        var s = NpdInputWiringTests.MakeSource(NpdInputWiringTests.BaseFacts(), confirmed: false);
        return s with { ParcelId = null, NotCovered = declared ? new(Guid.NewGuid(), s.Snapshot!.Id, Officer, Now, Why) : null };
    }

    [Fact]
    public async Task A_declared_case_does_not_ask_for_an_association_does_not_call_C1_and_carries_the_label()
    {
        var source = NotCoveredSource(); var net = new NoNetwork(); using var http = new HttpClient(net);
        var prepared = await new ConsolidatedCaseScreeningAdapter(http, Options.Create(new CaseScreeningOptions()), new Evidence(source.CaseId)).PrepareAsync(source, default);
        Assert.DoesNotContain(prepared.MissingInputs, m => m.StartsWith("Association required")); Assert.DoesNotContain(prepared.MissingInputs, m => m.StartsWith("Select the actual C1 parcel"));
        Assert.Equal(0, net.Calls);
        Assert.Contains(ConsolidatedCaseScreeningAdapter.NoC1SpatialEvidenceNote, prepared.Notes!);
        Assert.StartsWith("No C1 spatial evidence", ConsolidatedCaseScreeningAdapter.NoC1SpatialEvidenceNote);
    }

    [Fact]
    public async Task With_neither_state_the_case_still_blocks_with_Association_required()
    {
        var source = NotCoveredSource(declared: false); using var http = new HttpClient(new NoNetwork());
        var prepared = await new ConsolidatedCaseScreeningAdapter(http, Options.Create(new CaseScreeningOptions()), new Evidence(source.CaseId)).PrepareAsync(source, default);
        Assert.Contains(prepared.MissingInputs, m => m.StartsWith("Association required"));
    }

    [Fact]
    public void The_C4_input_carries_only_verified_facts_labelled_placeholders_and_no_C1_spatial_evidence()
    {
        var source = NotCoveredSource();
        var input = JsonSerializer.Deserialize<GovernanceScreeningCaseInputDto>(
            ConsolidatedCaseScreeningAdapter.BuildInput(source, null, NpdInputWiringTests.MakeEvidence(source), "digest"), CaseScreeningService.JsonOptions)!;
        Assert.Null(input.SpatialEvidence);
        Assert.Equal(ConsolidatedCaseScreeningAdapter.NotCoveredCadastralNumber, input.CadastralNumber);
        Assert.StartsWith(ConsolidatedCaseScreeningAdapter.NotCoveredParcelIdPrefix, input.ParcelId);
        Assert.Equal("", input.Province);                       // C1 is the only province source here: nothing is guessed
        Assert.Equal("Colombo", input.District);                // verified facts are still passed
        Assert.Equal("Colombo", input.DivisionalSecretariat);
        Assert.Equal(10m * 0.404685642m, input.ExtentHectares, 3);
    }

    [Fact]
    public void A_confirmed_parcel_is_unchanged_by_the_new_state()
    {
        var source = NpdInputWiringTests.MakeSource(NpdInputWiringTests.BaseFacts(), confirmed: true);
        var input = JsonSerializer.Deserialize<GovernanceScreeningCaseInputDto>(
            ConsolidatedCaseScreeningAdapter.BuildInput(source, NpdInputWiringTests.MakeParcel(), NpdInputWiringTests.MakeEvidence(source), "digest"), CaseScreeningService.JsonOptions)!;
        Assert.NotNull(input.SpatialEvidence); Assert.Equal("TEST-C1", input.CadastralNumber); Assert.Equal("Western", input.Province);
    }

    [Fact]
    public void The_values_sent_for_a_not_covered_case_are_explicitly_labelled_and_can_never_pass_for_a_C1_parcel()
    {
        // C4 refuses a null or blank parcel id and cadastral number (OrchestrateGovernanceScreeningCommand.cs:213-214), so null is impossible.
        var id = ConsolidatedCaseScreeningAdapter.NotCoveredParcelIdPrefix + Guid.NewGuid().ToString("D");
        Assert.False(Guid.TryParse(id, out _)); Assert.False(Guid.TryParse(ConsolidatedCaseScreeningAdapter.NotCoveredCadastralNumber, out _));
        Assert.StartsWith("NOT-COVERED-BY-C1", id); Assert.StartsWith("NOT-COVERED-BY-C1", ConsolidatedCaseScreeningAdapter.NotCoveredCadastralNumber);
    }

    // ---- C4 placeholders ---------------------------------------------------------------------------------------
    private static JsonElement Result(string overall, params object[] findings) =>
        JsonSerializer.SerializeToElement(new { assessmentId = Guid.NewGuid(), overallStatus = overall, requiredConditions = Array.Empty<string>(), consolidatedFindings = findings },
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
    private static object F(string name, string status, bool blocking = false, bool review = false) =>
        new { dimension = "X", itemName = name, status, details = "d", isBlocking = blocking, requiresHumanReview = review };

    [Fact]
    public void Applicant_Eligibility_and_Allocation_Route_are_listed_as_confirmed_elsewhere_and_do_not_hold_the_case()
    {
        var d = ScreeningDecisionMapper.Decide(Result("Cleared", F("Applicant Eligibility", "InsufficientInformation"), F("Allocation Route", "InsufficientInformation"), F("NPD-LOC-001", "Compliant")), ScreeningRuleApplicability.AllApply);
        Assert.Equal(ScreeningDecisionKinds.Cleared, d.Kind); Assert.Empty(d.MissingRuleInputs); Assert.Equal(2, d.ConfirmedOutsideScreening!.Count);
    }

    [Fact]
    public void Other_insufficient_information_still_holds_the_case_and_C4_overall_status_is_not_overridden()
    {
        var d = ScreeningDecisionMapper.Decide(Result("InsufficientInformation", F("Applicant Eligibility", "InsufficientInformation"), F("UnauthorizedConstruction", "InsufficientInformation")), ScreeningRuleApplicability.AllApply);
        Assert.Equal(ScreeningDecisionKinds.NeedsMoreInformation, d.Kind); Assert.Single(d.MissingRuleInputs); Assert.Contains("UnauthorizedConstruction", d.MissingRuleInputs[0]);
        var overallOnly = ScreeningDecisionMapper.Decide(Result("InsufficientInformation", F("Applicant Eligibility", "InsufficientInformation")), ScreeningRuleApplicability.AllApply);
        Assert.Equal(ScreeningDecisionKinds.NeedsMoreInformation, overallOnly.Kind);   // C4 itself still says insufficient: C3 does not clear it
    }

    [Fact]
    public void A_blocking_or_review_Applicant_Eligibility_finding_is_not_treated_as_a_placeholder()
    {
        Assert.False(ConfirmedOutsideScreeningItems.Is("Applicant Eligibility", "InsufficientInformation", blocking: true, review: false));
        Assert.False(ConfirmedOutsideScreeningItems.Is("Applicant Eligibility", "NonCompliant", false, false));
        Assert.False(ConfirmedOutsideScreeningItems.Is("NPD-LOC-001", "InsufficientInformation", false, false));
    }
}
