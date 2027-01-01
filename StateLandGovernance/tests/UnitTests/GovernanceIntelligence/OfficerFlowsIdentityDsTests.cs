using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using StateLandGovernance.GovernanceIntelligence.Application.Complaints;
using StateLandGovernance.GovernanceIntelligence.Application.OfficerFlows;
using StateLandGovernance.GovernanceIntelligence.Presentation.Controllers;
using Xunit;

namespace StateLandGovernance.UnitTests.GovernanceIntelligence;

/// <summary>DS membership for identity-store sessions comes from the trusted directory, never from a token claim.</summary>
public sealed class OfficerFlowsIdentityDsTests
{
    private static readonly Guid Officer = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private sealed class Directory(bool listed, bool unavailable = false) : IComplaintOfficerDirectory
    {
        public Task<bool> IsCommissionerAsync(Guid actor, CancellationToken ct) => Task.FromResult(false);
        public Task<ComplaintDirectorySnapshot> ReadAsync(CancellationToken ct)
        {
            if (unavailable) throw new CentralComplaintUnavailableException();
            ComplaintOfficer[] officers = listed ? [new(Officer, "Test DS officer", "DS-TEST")] : [];
            return Task.FromResult(new ComplaintDirectorySnapshot(officers, "test"));
        }
    }

    private sealed class Env : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "identity-ds-test";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class Store : IOfficerFlowStore
    {
        public int Reads;
        public Task<bool> ReadyAsync(CancellationToken ct) => Task.FromResult(true);
        public Task<IReadOnlyList<Investigation>> InvestigationsAsync(Guid actor, CancellationToken ct)
        { Reads++; return Task.FromResult<IReadOnlyList<Investigation>>([]); }
        public Task<Investigation> SaveAsync(Guid actor, SaveInvestigation input, CancellationToken ct) => throw new InvalidOperationException();
        public Task<Investigation> InvestigationAsync(Guid actor, Guid id, CancellationToken ct) => throw new InvalidOperationException();
        public Task<OfficerAssessment> EarlyAsync(Guid actor, EarlyRequest input, CancellationToken ct) => throw new InvalidOperationException();
        public Task<OfficerAssessment> AnomalyAsync(Guid actor, AnomalyRequest input, CancellationToken ct) => throw new InvalidOperationException();
        public Task<OfficerAssessment> GetAsync(Guid actor, Guid id, CancellationToken ct) => throw new InvalidOperationException();
        public Task<IReadOnlyList<OfficerAssessment>> HistoryAsync(Guid actor, CancellationToken ct) => throw new InvalidOperationException();
    }

    private static OfficerFlowsController Controller(Store store, Directory? directory, bool identitySession, string? institution = null)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { { "GovernanceIntelligence:KiwulaWorkspace:Enabled", "true" } }).Build();
        var controller = new OfficerFlowsController(store, new Env(), config, null, directory)
        { ControllerContext = new() { HttpContext = new DefaultHttpContext() } };
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, Officer.ToString()), new(ClaimTypes.Role, "Officer") };
        if (identitySession) claims.Add(new Claim("identity_session", Guid.NewGuid().ToString("D")));
        if (institution != null) claims.Add(new Claim("institution", institution));
        controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "authenticated-test"));
        return controller;
    }

    [Fact]
    public async Task IdentitySession_ListedInDirectory_IsTreatedAsDs()
    {
        var store = new Store();
        Assert.IsType<OkObjectResult>(await Controller(store, new Directory(true), identitySession: true).Investigations(default));
        Assert.Equal(1, store.Reads);
    }

    [Fact]
    public async Task IdentitySession_NotListed_IsForbiddenBeforeTheStore()
    {
        var store = new Store();
        Assert.IsType<ForbidResult>(await Controller(store, new Directory(false), identitySession: true).Investigations(default));
        Assert.Equal(0, store.Reads);
    }

    [Fact]
    public async Task IdentitySession_DirectoryUnavailable_FailsClosed()
    {
        var store = new Store();
        Assert.IsType<ForbidResult>(await Controller(store, new Directory(true, unavailable: true), identitySession: true).Investigations(default));
        Assert.Equal(0, store.Reads);
    }

    [Fact]
    public async Task IdentitySession_WithNoDirectoryRegistered_IsForbidden()
    {
        var store = new Store();
        Assert.IsType<ForbidResult>(await Controller(store, null, identitySession: true).Investigations(default));
        Assert.Equal(0, store.Reads);
    }

    [Fact]
    public async Task NonIdentitySession_IsNeverAdmittedByTheDirectory()
    {
        var store = new Store();
        Assert.IsType<ForbidResult>(await Controller(store, new Directory(true), identitySession: false).Investigations(default));
        Assert.Equal(0, store.Reads);
    }

    [Fact]
    public async Task ExistingInstitutionClaimPath_IsUnchanged()
    {
        var store = new Store();
        Assert.IsType<OkObjectResult>(await Controller(store, null, identitySession: false, institution: "DS").Investigations(default));
        Assert.Equal(1, store.Reads);
    }
}
