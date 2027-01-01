namespace StateLandGovernance.UnitTests.WorkflowGovernance.Application;

using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StateLandGovernance.WorkflowGovernance.Application;
using StateLandGovernance.WorkflowGovernance.Infrastructure;
using Microsoft.Extensions.Options;
using StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;
using StateLandGovernance.WorkflowGovernance.Application.Exceptions;
using StateLandGovernance.WorkflowGovernance.Application.Interfaces;
using StateLandGovernance.WorkflowGovernance.Domain.ParcelLinks;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Integrations;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Persistence;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Persistence.Entities;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Repositories;
using StateLandGovernance.WorkflowGovernance.Presentation.Controllers;

/// <summary>The officer-confirmed case-to-parcel link: domain rules, application rules, the database model, the API gate and the
/// screening adapter. Nothing here needs a live database; the Npgsql address below is never opened.</summary>
public sealed class CaseParcelLinkTests
{
    private static readonly DateTime Now = new(2026, 12, 26, 9, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Officer = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid OtherOfficer = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid ParcelA = Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa");
    private static readonly Guid ParcelB = Guid.Parse("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb");

    // ---- domain -----------------------------------------------------------------------------------------------
    [Fact]
    public void Domain_first_confirm_creates_one_active_link_and_a_Confirmed_event()
    {
        var caseId = Guid.NewGuid();
        var history = new CaseParcelLinkHistory(caseId, []);
        var change = history.Confirm(ParcelA, Officer, "  Title deed matches  ", 0, Now);
        Assert.NotNull(change.NewLink); Assert.Null(change.RevokedLink);
        Assert.Equal(ParcelLinkEventTypes.Confirmed, change.Event.EventType);
        Assert.Equal("Title deed matches", change.NewLink!.Reason);
        Assert.Equal(1, change.NewLink.RowVersion);
        Assert.Equal(ParcelA, history.Active!.ParcelId);
        Assert.Equal(1, history.Links.Count(x => x.IsActive));
    }

    [Fact]
    public void Domain_changing_the_parcel_revokes_the_old_link_and_keeps_exactly_one_active()
    {
        var history = new CaseParcelLinkHistory(Guid.NewGuid(), []);
        var first = history.Confirm(ParcelA, Officer, "first", 0, Now).NewLink!;
        var change = history.Confirm(ParcelB, Officer, "survey shows lot B", history.Revision, Now.AddMinutes(5));
        Assert.Equal(ParcelLinkEventTypes.Changed, change.Event.EventType);
        Assert.Equal(ParcelA, change.Event.PreviousParcelId);
        Assert.Equal(ParcelB, change.Event.ParcelId);
        Assert.Equal(first.Id, change.NewLink!.SupersedesLinkId);
        Assert.False(first.IsActive);
        Assert.Equal(Officer, first.RevokedBy);
        Assert.Single(history.Links, x => x.IsActive);
        Assert.Equal(ParcelB, history.Active!.ParcelId);
        Assert.Equal(2, history.Revision);
    }

    [Fact]
    public void Domain_revoke_records_the_previous_parcel_and_leaves_no_active_link()
    {
        var history = new CaseParcelLinkHistory(Guid.NewGuid(), []);
        history.Confirm(ParcelA, Officer, "first", 0, Now);
        var change = history.Revoke(Officer, "wrong lot", history.Revision, Now.AddMinutes(1));
        Assert.Equal(ParcelLinkEventTypes.Revoked, change.Event.EventType);
        Assert.Equal(ParcelA, change.Event.PreviousParcelId);
        Assert.Null(change.Event.ParcelId);
        Assert.Null(history.Active);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Domain_a_reason_is_required(string reason)
    {
        var history = new CaseParcelLinkHistory(Guid.NewGuid(), []);
        Assert.Throws<ParcelLinkValidationException>(() => history.Confirm(ParcelA, Officer, reason, 0, Now));
        history.Confirm(ParcelA, Officer, "ok", 0, Now);
        Assert.Throws<ParcelLinkValidationException>(() => history.Revoke(Officer, reason, history.Revision, Now));
    }

    [Fact]
    public void Domain_a_stale_revision_and_the_same_parcel_are_conflicts()
    {
        var history = new CaseParcelLinkHistory(Guid.NewGuid(), []);
        history.Confirm(ParcelA, Officer, "first", 0, Now);
        Assert.Throws<ParcelLinkConflictException>(() => history.Confirm(ParcelB, Officer, "late", 0, Now));
        Assert.Throws<ParcelLinkConflictException>(() => history.Confirm(ParcelA, Officer, "again", history.Revision, Now));
        Assert.Throws<ParcelLinkConflictException>(() => new CaseParcelLinkHistory(Guid.NewGuid(), []).Revoke(Officer, "none", 0, Now));
    }

    [Fact]
    public void Domain_two_active_links_in_stored_history_is_rejected()
    {
        var caseId = Guid.NewGuid();
        CaseParcelLink Link(int v, Guid parcel) => new(Guid.NewGuid(), caseId, parcel, Officer, Now, "r", CaseParcelLink.OfficerConfirmed, null, v);
        Assert.Throws<ParcelLinkConflictException>(() => new CaseParcelLinkHistory(caseId, [Link(1, ParcelA), Link(2, ParcelB)]));
    }

    // ---- application ------------------------------------------------------------------------------------------
    private sealed class FakeLinkStore : ICaseParcelLinkStore
    {
        public readonly List<CaseParcelLink> Links = [];
        public readonly List<ParcelLinkAuditEvent> Events = [];
        public Task<CaseParcelLink?> GetActiveAsync(Guid caseId, CancellationToken ct = default) => Task.FromResult(Links.SingleOrDefault(x => x.CaseId == caseId && x.IsActive));
        public Task<CaseParcelLinkHistory> GetHistoryAsync(Guid caseId, CancellationToken ct = default) => Task.FromResult(new CaseParcelLinkHistory(caseId, Links.Where(x => x.CaseId == caseId)));
        public Task<IReadOnlyList<ParcelLinkAuditEvent>> ListEventsAsync(Guid caseId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ParcelLinkAuditEvent>>(Events.Where(x => x.CaseId == caseId).ToList());
        public Task SaveAsync(ParcelLinkChange change, CancellationToken ct = default)
        {
            if (change.NewLink is { } l && !Links.Contains(l)) Links.Add(l);
            Events.Add(change.Event); return Task.CompletedTask;
        }
    }
    private sealed class FakeParcels(ParcelLookupResult result) : IParcelDirectory
    {
        public int Calls;
        public Task<ParcelLookupResult> LookupAsync(Guid parcelId, CancellationToken ct = default) { Calls++; return Task.FromResult(result); }
    }
    private sealed class FakeAssignments(Guid caseId, Guid? assignedActor, string[]? capabilities = null, DateTimeOffset? validUntil = null) : ICaseAssignmentStore
    {
        private CaseAssignmentState State => new(caseId, 1, null, "DS", null, null, "Assigned",
            assignedActor is null ? null : new CaseReviewerGrant(Guid.NewGuid(), assignedActor.Value, "DS", Guid.NewGuid(),
                capabilities ?? ["CaseWorkspaceReviewer"], Guid.NewGuid(), "test", DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(-1),
                validUntil ?? DateTimeOffset.UtcNow.AddDays(1)), []);
        public Task<CaseAssignmentState?> ReadAsync(Guid id, CancellationToken ct = default) => Task.FromResult<CaseAssignmentState?>(id == caseId ? State : null);
        public Task<CaseAssignmentState> EnsureAsync(Guid id, CancellationToken ct = default) => Task.FromResult(State);
        public Task<bool> DocumentBelongsAsync(Guid id, Guid doc, CancellationToken ct = default) => Task.FromResult(true);
        public Task<CaseAssignmentState> SaveAsync(CaseAssignmentState next, int revision, CancellationToken ct = default) => Task.FromResult(next);
        public Task<IReadOnlyList<IntakeCaseSummary>> ListAsync(Guid? a, Guid? r, string? o, bool u, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<IntakeCaseSummary>>([]);
        public Task<IReadOnlyList<IntakeJurisdictionPolicy>> PoliciesAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<IntakeJurisdictionPolicy>>([]);
        public Task PublishPolicyAsync(IntakeJurisdictionPolicy p, CancellationToken ct = default) => Task.CompletedTask;
    }
    private sealed class FakeScreening(Guid caseId, Guid? assessedParcel) : ICaseScreeningReadiness
    {
        public Task<CaseScreeningState> GetAsync(Guid id, Guid? snapshotId, Guid? parcelId, CancellationToken ct) => Task.FromResult(new CaseScreeningState(
            caseId, 1, null, assessedParcel, "Assessed", true, [],
            assessedParcel is null ? null : new StoredCaseScreening("c3-c4-v1", caseId, Guid.NewGuid(), assessedParcel, "f", "p", JsonSerializer.SerializeToElement(new { }))));
    }

    private static (CaseParcelLinkService Service, FakeLinkStore Store, FakeParcels Parcels, Guid CaseId) Build(Guid? assigned = null,
        ParcelLookupResult lookup = ParcelLookupResult.Found, Guid? assessedParcel = null, bool withScreening = true, string[]? capabilities = null)
    {
        var fixture = ScreeningOrchestrationTests.CreateCaseWithVerifiedSnapshot();
        var cases = new InMemoryLeaseCaseRepository(); cases.AddAsync(fixture.LeaseCase).GetAwaiter().GetResult();
        var caseId = fixture.LeaseCase.Id.Value;
        var store = new FakeLinkStore(); var parcels = new FakeParcels(lookup);
        var service = new CaseParcelLinkService(store, new FakeAssignments(caseId, assigned ?? Officer, capabilities), parcels, cases, TimeProvider.System,
            withScreening ? new FakeScreening(caseId, assessedParcel) : null);
        return (service, store, parcels, caseId);
    }

    [Fact]
    public async Task Application_the_assigned_officer_confirms_and_the_audit_event_records_who_and_why()
    {
        var (service, store, _, caseId) = Build();
        var state = await service.ConfirmAsync(caseId, Officer, new(ParcelA, "Matches the deed", 0), default);
        Assert.Equal(ParcelA, state.Active!.ParcelId);
        Assert.Equal(Officer, state.Active.ConfirmedByActorId);
        Assert.Equal(1, state.Revision);
        var evt = Assert.Single(store.Events);
        Assert.Equal(ParcelLinkEventTypes.Confirmed, evt.EventType); Assert.Equal(Officer, evt.ActorId); Assert.Equal("Matches the deed", evt.Reason);
    }

    [Fact]
    public async Task Application_changing_the_parcel_is_audited_with_the_previous_parcel()
    {
        var (service, store, _, caseId) = Build();
        await service.ConfirmAsync(caseId, Officer, new(ParcelA, "first", 0), default);
        var state = await service.ConfirmAsync(caseId, Officer, new(ParcelB, "corrected", 1), default);
        Assert.Equal(ParcelB, state.Active!.ParcelId);
        var changed = store.Events.Single(e => e.EventType == ParcelLinkEventTypes.Changed);
        Assert.Equal(ParcelA, changed.PreviousParcelId); Assert.Equal(ParcelB, changed.ParcelId);
        Assert.Equal(1, store.Links.Count(x => x.IsActive));
    }

    [Fact]
    public async Task Application_an_officer_who_is_not_assigned_is_refused_for_every_operation()
    {
        var (service, store, _, caseId) = Build(assigned: OtherOfficer);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetAsync(caseId, default).ContinueWith(async _ => await service.RequireAssignedOfficerAsync(caseId, Officer, default)).Unwrap());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ConfirmAsync(caseId, Officer, new(ParcelA, "x", 0), default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.RevokeAsync(caseId, Officer, new("x", 0), default));
        Assert.Empty(store.Links); Assert.Empty(store.Events);
    }

    [Fact]
    public async Task Application_not_covered_by_C1_is_declared_by_the_assigned_officer_audited_and_idempotent()
    {
        var (service, store, _, caseId) = Build();
        var state = await service.DeclareNotCoveredAsync(caseId, Officer, new("C1 holds no parcel for this proposal.", 0), default);
        Assert.Equal(ParcelLinkStates.NotCoveredByC1, state.State); Assert.Null(state.Active); Assert.NotNull(state.NotCovered); Assert.False(state.NotCovered!.Stale);
        Assert.Equal(Officer, state.NotCovered.DeclaredByActorId);
        var evt = Assert.Single(store.Events); Assert.Equal(ParcelLinkEventTypes.NotCoveredDeclared, evt.EventType); Assert.Equal(Officer, evt.ActorId);
        var again = await service.DeclareNotCoveredAsync(caseId, Officer, new("C1 holds no parcel for this proposal.", state.Revision), default);
        Assert.Equal(state.Revision, again.Revision); Assert.Single(store.Events);   // idempotent: no second row, no second event
    }

    [Fact]
    public async Task Application_not_covered_by_C1_is_refused_for_an_officer_who_is_not_assigned()
    {
        var (service, store, _, caseId) = Build(assigned: OtherOfficer);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.DeclareNotCoveredAsync(caseId, Officer, new("C1 holds no parcel for this proposal.", 0), default));
        Assert.Empty(store.Links); Assert.Empty(store.Events);
    }

    [Fact]
    public async Task Application_switching_between_a_confirmed_parcel_and_not_covered_keeps_one_active_state_and_audits_both_ways()
    {
        var (service, store, _, caseId) = Build();
        await service.ConfirmAsync(caseId, Officer, new(ParcelA, "deed", 0), default);
        var declared = await service.DeclareNotCoveredAsync(caseId, Officer, new("The deed was wrong; C1 has no parcel.", 1), default);
        Assert.Equal(ParcelLinkStates.NotCoveredByC1, declared.State); Assert.Equal(1, store.Links.Count(x => x.IsActive));
        Assert.Contains(store.Events, e => e.EventType == ParcelLinkEventTypes.NotCoveredDeclared && e.PreviousParcelId == ParcelA);
        var back = await service.ConfirmAsync(caseId, Officer, new(ParcelB, "found in C1", declared.Revision), default);
        Assert.Equal(ParcelLinkStates.ParcelConfirmed, back.State); Assert.Equal(ParcelB, back.Active!.ParcelId); Assert.Null(back.NotCovered); Assert.Equal(1, store.Links.Count(x => x.IsActive));
        Assert.Contains(store.Events, e => e.EventType == ParcelLinkEventTypes.Changed && e.PreviousParcelId is null);
    }

    [Fact]
    public async Task Application_a_declaration_goes_stale_when_the_verified_facts_change()
    {
        var (service, store, _, caseId) = Build();
        await service.DeclareNotCoveredAsync(caseId, Officer, new("C1 holds no parcel for this proposal.", 0), default);
        var link = store.Links.Single();
        Assert.Equal(ParcelLinkStates.NotCoveredStale, CaseParcelLinkService.StateOf(link, Guid.NewGuid()));
    }

    [Fact]
    public async Task Application_a_grant_without_the_reviewer_capability_is_refused()
    {
        var (service, _, _, caseId) = Build(capabilities: ["FactVerifier"]);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ConfirmAsync(caseId, Officer, new(ParcelA, "x", 0), default));
    }

    [Fact]
    public async Task Application_an_expired_grant_is_refused()
    {
        var fixture = ScreeningOrchestrationTests.CreateCaseWithVerifiedSnapshot();
        var cases = new InMemoryLeaseCaseRepository(); await cases.AddAsync(fixture.LeaseCase);
        var caseId = fixture.LeaseCase.Id.Value;
        var service = new CaseParcelLinkService(new FakeLinkStore(), new FakeAssignments(caseId, Officer, validUntil: DateTimeOffset.UtcNow.AddMinutes(-1)),
            new FakeParcels(ParcelLookupResult.Found), cases, TimeProvider.System);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ConfirmAsync(caseId, Officer, new(ParcelA, "x", 0), default));
    }

    [Fact]
    public async Task Application_two_officers_cannot_both_win_with_the_same_expected_revision()
    {
        var (service, _, _, caseId) = Build();
        await service.ConfirmAsync(caseId, Officer, new(ParcelA, "first", 0), default);
        var ex = await Assert.ThrowsAsync<ParcelLinkConflictException>(() => service.ConfirmAsync(caseId, Officer, new(ParcelB, "second, stale", 0), default));
        Assert.Contains("changed since you loaded", ex.Message);
    }

    [Fact]
    public async Task Application_the_parcel_must_exist_in_C1()
    {
        var (missing, store, _, caseId) = Build(lookup: ParcelLookupResult.NotFound);
        await Assert.ThrowsAsync<ParcelLinkValidationException>(() => missing.ConfirmAsync(caseId, Officer, new(ParcelA, "x", 0), default));
        Assert.Empty(store.Links);
        var (down, store2, _, caseId2) = Build(lookup: ParcelLookupResult.Unavailable);
        await Assert.ThrowsAsync<InvalidOperationException>(() => down.ConfirmAsync(caseId2, Officer, new(ParcelA, "x", 0), default));
        Assert.Empty(store2.Links);
    }

    [Fact]
    public async Task Application_a_missing_reason_fails_before_C1_is_asked()
    {
        var (service, _, parcels, caseId) = Build();
        await Assert.ThrowsAsync<ParcelLinkValidationException>(() => service.ConfirmAsync(caseId, Officer, new(ParcelA, " ", 0), default));
        Assert.Equal(0, parcels.Calls);
    }

    [Fact]
    public async Task Application_changing_parcel_after_screening_assessed_another_one_needs_an_explicit_acknowledgement()
    {
        var (service, store, _, caseId) = Build(assessedParcel: ParcelA);
        var ex = await Assert.ThrowsAsync<ParcelLinkConflictException>(() => service.ConfirmAsync(caseId, Officer, new(ParcelB, "switch", 0), default));
        Assert.Contains("run screening again", ex.Message);
        Assert.Empty(store.Links);
        var ok = await service.ConfirmAsync(caseId, Officer, new(ParcelB, "switch", 0, AcknowledgeStaleScreening: true), default);
        Assert.Equal(ParcelB, ok.Active!.ParcelId);
        // Confirming the parcel that was already assessed never needs the acknowledgement.
        var (same, _, _, sameCase) = Build(assessedParcel: ParcelA);
        Assert.Equal(ParcelA, (await same.ConfirmAsync(sameCase, Officer, new(ParcelA, "same", 0), default)).Active!.ParcelId);
    }

    [Fact]
    public async Task Application_an_unknown_case_is_not_found()
    {
        var (service, _, _, _) = Build();
        await Assert.ThrowsAsync<LeaseCaseNotFoundException>(() => service.GetAsync(Guid.NewGuid(), default));
    }

    // ---- database model (no connection is opened) --------------------------------------------------------------
    private static WorkflowGovernanceDbContext Db() => new(new DbContextOptionsBuilder<WorkflowGovernanceDbContext>()
        .UseNpgsql("Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none").Options);

    [Fact]
    public void Infrastructure_one_active_link_per_case_is_enforced_by_a_unique_partial_index()
    {
        using var db = Db();
        var entity = db.Model.FindEntityType(typeof(CaseParcelLinkEntity))!;
        Assert.Equal("case_parcel_links", entity.GetTableName());
        var active = entity.GetIndexes().Single(i => i.GetDatabaseName() == "ux_case_parcel_links_one_active_per_case");
        Assert.True(active.IsUnique);
        Assert.Equal(["CaseId"], active.Properties.Select(p => p.Name));
        Assert.Equal("revoked_at_utc IS NULL", active.GetFilter());
        var version = entity.GetIndexes().Single(i => i.GetDatabaseName() == "ux_case_parcel_links_case_row_version");
        Assert.True(version.IsUnique);
        Assert.Equal(["CaseId", "RowVersion"], version.Properties.Select(p => p.Name));
    }

    [Fact]
    public void Infrastructure_the_link_table_uses_the_requested_columns()
    {
        using var db = Db();
        var entity = db.Model.FindEntityType(typeof(CaseParcelLinkEntity))!;
        var table = Microsoft.EntityFrameworkCore.Metadata.StoreObjectIdentifier.Table("case_parcel_links", WorkflowGovernanceDbContext.SchemaName);
        var columns = entity.GetProperties().Select(p => p.GetColumnName(table)).OrderBy(x => x).ToArray();
        Assert.Equal(new[] { "case_id", "confirmed_at_utc", "confirmed_by_actor_id", "id", "parcel_id", "reason", "revoked_at_utc", "revoked_by",
            "row_version", "source", "supersedes_link_id" }, columns);
    }

    [Fact]
    public async Task Infrastructure_audit_events_are_append_only_and_links_are_never_deleted()
    {
        await using var db = Db();
        var evt = new CaseParcelLinkEventEntity { Id = Guid.NewGuid(), CaseId = Guid.NewGuid(), LinkId = Guid.NewGuid(), EventType = "ParcelLinkConfirmed", ActorId = Officer, Reason = "r", OccurredAtUtc = Now };
        db.Attach(evt).State = EntityState.Modified;
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        db.Attach(new CaseParcelLinkEntity { Id = Guid.NewGuid(), CaseId = Guid.NewGuid() }).State = EntityState.Deleted;
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    // ---- API gate ---------------------------------------------------------------------------------------------
    [Fact]
    public async Task Api_a_caller_who_is_not_the_assigned_officer_gets_403_from_the_exception_filter()
    {
        var (service, _, _, caseId) = Build(assigned: OtherOfficer);
        var controller = new CaseParcelLinkController(service) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext
        {
            User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
                [new(System.Security.Claims.ClaimTypes.NameIdentifier, Officer.ToString()), new(System.Security.Claims.ClaimTypes.Role, "Officer")], "test"))
        } } };
        foreach (var call in new Func<Task<IActionResult>>[]
        {
            () => controller.Get(caseId, default),
            () => controller.Put(caseId, new(ParcelA, "x", 0), default),
            () => controller.Delete(caseId, new("x", 0), default),
        })
        {
            var ex = await Assert.ThrowsAsync<UnauthorizedAccessException>(call);
            var context = new ExceptionContext(new ActionContext(controller.HttpContext, new RouteData(), new ActionDescriptor()), []) { Exception = ex };
            new CaseManagementExceptionFilterAttribute().OnException(context);
            Assert.Equal(403, Assert.IsType<ObjectResult>(context.Result).StatusCode);
        }
    }

    [Fact]
    public async Task Api_the_assigned_officer_gets_the_state_back()
    {
        var (service, _, _, caseId) = Build();
        var controller = new CaseParcelLinkController(service) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext
        {
            User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
                [new(System.Security.Claims.ClaimTypes.NameIdentifier, Officer.ToString())], "test"))
        } } };
        var put = Assert.IsType<OkObjectResult>(await controller.Put(caseId, new(ParcelA, "deed", 0), default));
        Assert.Equal(ParcelA, Assert.IsType<CaseParcelLinkStateDto>(put.Value).Active!.ParcelId);
        var get = Assert.IsType<OkObjectResult>(await controller.Get(caseId, default));
        Assert.Equal(1, Assert.IsType<CaseParcelLinkStateDto>(get.Value).Revision);
    }

    [Fact]
    public void Api_a_validation_error_is_a_400_and_a_stale_revision_is_a_409()
    {
        static int Status(Exception ex)
        {
            var context = new ExceptionContext(new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor()), []) { Exception = ex };
            new CaseManagementExceptionFilterAttribute().OnException(context);
            return Assert.IsType<ObjectResult>(context.Result).StatusCode!.Value;
        }
        Assert.Equal(400, Status(new ParcelLinkValidationException("reason")));
        Assert.Equal(409, Status(new ParcelLinkConflictException("stale")));
    }

    // ---- extent acknowledgement endpoint: the assigned officer only ----
    private static CaseExtentAcknowledgementController AcknowledgementController(CaseParcelLinkService service, Guid? actor)
    {
        var claims = actor is null ? [] : new[] { new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, actor.Value.ToString()) };
        return new(service, null!) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext
            { User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(claims, "test")) } } };
    }

    [Fact]
    public async Task Acknowledgement_another_officer_is_refused_before_anything_is_stored()
    {
        var (service, _, _, caseId) = Build();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            AcknowledgementController(service, Guid.NewGuid()).Post(caseId, new(Guid.NewGuid(), "A reason that is long enough."), default));
    }

    [Fact]
    public async Task Acknowledgement_an_identity_without_an_actor_id_is_refused()
    {
        var (service, _, _, caseId) = Build();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            AcknowledgementController(service, null).Post(caseId, new(Guid.NewGuid(), "A reason that is long enough."), default));
    }

    [Fact]
    public async Task Acknowledgement_the_assigned_officer_passes_the_assignment_gate()
    {
        var (service, _, _, caseId) = Build();
        await service.RequireAssignedOfficerAsync(caseId, Officer, default);   // does not throw
        // Past the gate the controller needs the screening service; with none supplied it fails there, not with a refusal.
        await Assert.ThrowsAsync<NullReferenceException>(() =>
            AcknowledgementController(service, Officer).Post(caseId, new(Guid.NewGuid(), "A reason that is long enough."), default));
    }

    [Fact]
    public async Task Acknowledgement_an_officer_whose_assignment_lacks_the_reviewer_capability_is_refused()
    {
        var (service, _, _, caseId) = Build(capabilities: ["FactVerifier"]);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            AcknowledgementController(service, Officer).Post(caseId, new(Guid.NewGuid(), "A reason that is long enough."), default));
    }

    // ---- screening adapter ------------------------------------------------------------------------------------
    private sealed class MissingC1Handler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }
    private static async Task<PreparedCaseScreening> Prepare(CaseScreeningSource source)
    {
        using var http = new HttpClient(new MissingC1Handler());
        var adapter = new ConsolidatedCaseScreeningAdapter(http, Options.Create(new CaseScreeningOptions()), new UnavailableScreeningEvidenceProvider());
        return await adapter.PrepareAsync(source, default);
    }
    private const string AssociationMessage = "authoritative case-to-parcel association is required";

    [Fact]
    public async Task Adapter_a_parcel_from_the_page_alone_does_not_clear_the_association_requirement()
    {
        var prepared = await Prepare(new CaseScreeningSource(Guid.NewGuid(), "APP-1", null, [], ParcelA));
        Assert.Contains(prepared.MissingInputs, x => x.Contains(AssociationMessage));
    }

    [Fact]
    public async Task Adapter_a_confirmed_link_for_the_same_parcel_clears_the_association_requirement()
    {
        var caseId = Guid.NewGuid();
        var source = new CaseScreeningSource(caseId, "APP-1", null, [], ParcelA, ConfirmedLink: new ConfirmedParcelLink(Guid.NewGuid(), ParcelA, Officer, Now));
        var prepared = await Prepare(source);
        Assert.DoesNotContain(prepared.MissingInputs, x => x.Contains(AssociationMessage));
        // Everything C1 and C4 still cannot confirm stays listed: a confirmed link is not proof of overlap clearance.
        Assert.Contains(prepared.MissingInputs, x => x.Contains("Unknown cannot be sent"));
    }

    [Fact]
    public async Task Adapter_a_confirmed_link_for_a_different_parcel_does_not_clear_it()
    {
        var source = new CaseScreeningSource(Guid.NewGuid(), "APP-1", null, [], ParcelB, ConfirmedLink: new ConfirmedParcelLink(Guid.NewGuid(), ParcelA, Officer, Now));
        Assert.Contains((await Prepare(source)).MissingInputs, x => x.Contains(AssociationMessage));
    }

    [Fact]
    public async Task Screening_service_prefers_the_confirmed_parcel_and_reports_a_different_proposal()
    {
        var services = new ServiceCollection(); services.AddWorkflowGovernanceApplication(); services.AddWorkflowGovernanceInfrastructure(true);
        var adapter = new CapturingAdapter(); services.AddSingleton<IConsolidatedCaseScreeningAdapter>(adapter);
        var store = new FakeLinkStore(); services.AddSingleton<ICaseParcelLinkReader>(store);
        using var provider = services.BuildServiceProvider(); using var scope = provider.CreateScope(); var sp = scope.ServiceProvider;
        var fixture = ScreeningOrchestrationTests.CreateCaseWithVerifiedSnapshot();
        await sp.GetRequiredService<ILeaseCaseRepository>().AddAsync(fixture.LeaseCase);
        await sp.GetRequiredService<IGovernedDocumentRepository>().AddAsync(fixture.Document);
        await sp.GetRequiredService<IDocumentAnalysisRepository>().AddAsync(fixture.Analysis);
        var caseId = fixture.LeaseCase.Id.Value;
        store.Links.Add(new CaseParcelLink(Guid.NewGuid(), caseId, ParcelA, Officer, Now, "deed", CaseParcelLink.OfficerConfirmed, null, 1));
        var service = sp.GetRequiredService<CaseScreeningService>();
        // No parcel from the page: the confirmed one is used.
        var state = await service.GetAsync(caseId, null, null, default);
        Assert.Equal(ParcelA, state.ParcelId); Assert.True(state.ParcelConfirmed);
        Assert.Equal(ParcelA, adapter.Last!.ParcelId); Assert.NotNull(adapter.Last.ConfirmedLink);
        // A different parcel from the page is a proposal only: the confirmed one still wins and the mismatch is listed.
        var other = await service.GetAsync(caseId, null, ParcelB, default);
        Assert.Equal(ParcelA, other.ParcelId);
        Assert.Contains(other.MissingInputs, x => x.StartsWith("Parcel mismatch:") && x.Contains("not the officer-confirmed parcel"));
    }

    // ---- single source of truth for "this case is bound to this parcel" -------------------------------------------
    private sealed class BoundEvidence(Guid caseId, Guid parcelId) : IScreeningEvidenceProvider
    {
        // What an evidence review would return: it names a case and a parcel the officer typed.
        public Task<ScreeningEvidenceContext> ReadAsync(Guid c, Guid? p, CancellationToken ct) =>
            Task.FromResult(new ScreeningEvidenceContext("EV:1", "{}", "{}", [], caseId, parcelId));
    }
    private static async Task<PreparedCaseScreening> PrepareWith(IScreeningEvidenceProvider evidence, CaseScreeningSource source)
    {
        using var http = new HttpClient(new MissingC1Handler());
        return await new ConsolidatedCaseScreeningAdapter(http, Options.Create(new CaseScreeningOptions()), evidence).PrepareAsync(source, default);
    }

    [Fact]
    public async Task Adapter_an_evidence_review_that_names_the_parcel_does_not_bind_the_case()
    {
        var caseId = Guid.NewGuid();
        var prepared = await PrepareWith(new BoundEvidence(caseId, ParcelA), new CaseScreeningSource(caseId, "APP-1", null, [], ParcelA));
        Assert.Contains(prepared.MissingInputs, x => x.StartsWith("Association required:") && x.Contains(AssociationMessage));
    }

    [Fact]
    public async Task Adapter_only_the_confirmed_link_binds_even_when_the_evidence_review_names_the_same_parcel()
    {
        var caseId = Guid.NewGuid();
        var source = new CaseScreeningSource(caseId, "APP-1", null, [], ParcelA, ConfirmedLink: new ConfirmedParcelLink(Guid.NewGuid(), ParcelA, Officer, Now));
        var prepared = await PrepareWith(new BoundEvidence(caseId, ParcelA), source);
        Assert.DoesNotContain(prepared.MissingInputs, x => x.Contains(AssociationMessage));
    }

    [Fact]
    public async Task Adapter_an_evidence_review_for_another_parcel_does_not_replace_the_confirmed_link()
    {
        var caseId = Guid.NewGuid();
        // The page proposed ParcelB and the evidence review also names ParcelB, but the confirmed parcel is ParcelA.
        var source = new CaseScreeningSource(caseId, "APP-1", null, [], ParcelB, ConfirmedLink: new ConfirmedParcelLink(Guid.NewGuid(), ParcelA, Officer, Now));
        var prepared = await PrepareWith(new BoundEvidence(caseId, ParcelB), source);
        Assert.Contains(prepared.MissingInputs, x => x.Contains(AssociationMessage));
    }

    private sealed class CapturingAdapter : IConsolidatedCaseScreeningAdapter
    {
        public CaseScreeningSource? Last;
        public Task<PreparedCaseScreening> PrepareAsync(CaseScreeningSource source, CancellationToken ct)
        { Last = source; return Task.FromResult(new PreparedCaseScreening("i", "p", null, [])); }
        public Task<JsonElement> EvaluateAsync(PreparedCaseScreening prepared, CancellationToken ct) => throw new InvalidOperationException();
        public Task EnsureCanEvaluateAsync(PreparedCaseScreening prepared, CancellationToken ct) => Task.CompletedTask;
    }

    [Fact]
    public void A_stored_assessments_parcel_is_not_a_proposal_once_a_link_is_confirmed()
    {
        var stored = Guid.NewGuid(); var typed = Guid.NewGuid();
        Assert.Equal(stored, CaseScreeningService.DefaultProposedParcel(null, stored, hasConfirmedLink: false));   // old behaviour kept without a link
        Assert.Null(CaseScreeningService.DefaultProposedParcel(null, stored, hasConfirmedLink: true));            // no false "Parcel mismatch"
        Assert.Equal(typed, CaseScreeningService.DefaultProposedParcel(typed, stored, hasConfirmedLink: true));   // a real proposal still reaches the mismatch check
        Assert.Null(CaseScreeningService.DefaultProposedParcel(Guid.Empty, stored, hasConfirmedLink: false));     // explicit empty still clears
    }
}
