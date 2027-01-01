using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using StateLandGovernance.Shared.Infrastructure.Configuration;
using StateLandGovernance.WorkflowGovernance.Domain.ProposalContent;
using StateLandGovernance.WorkflowGovernance.Domain.DocumentCompleteness;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Persistence;

if (args.Length == 1 && args[0] == "--provision-development-screening") { await PortalResearchProvisioner.RunAsync(); return; }

if (args.Length == 1 && args[0] == "--provision-development-12acre") { await PortalResearchProvisioner.RunAsync(twelveAcre: true); return; }
if (args.Length == 2 && args[0] == "--provision-development-matching-parcel" && Guid.TryParse(args[1], out var matchingParcelId) && matchingParcelId != Guid.Empty) { await PortalResearchProvisioner.RunAsync(matchingParcel: matchingParcelId); return; }
if (args.Length == 1 && args[0] == "--provision-development-not-covered") { await PortalResearchProvisioner.RunAsync(notCovered: true); return; }
if (args.Length == 1 && args[0] == "--provision-development-review") { await PortalResearchProvisioner.RunAsync(reviewFixture: true); return; }

if (args.Length == 1 && args[0] == "--list-development-cases")
{
    EnvFileLoader.LoadFromRepositoryRoot();
    var conn = Environment.GetEnvironmentVariable("WORKFLOW_GOVERNANCE_CONNECTION") ?? throw new InvalidOperationException("Missing C3 connection.");
    var target = new Npgsql.NpgsqlConnectionStringBuilder(conn);
    if (target.Host is not ("localhost" or "127.0.0.1") || target.Database != "state_land_governance")
        throw new InvalidOperationException("Local development database only.");
    await using var context = new WorkflowGovernanceDbContext(new DbContextOptionsBuilder<WorkflowGovernanceDbContext>().UseNpgsql(conn).Options);
    var cases = await context.LeaseCases.AsNoTracking().OrderByDescending(x => x.CreatedAt)
        .Select(x => new { x.Id, x.ApplicationReference, x.CreatedByActorId, x.Status, x.CreatedAt }).ToListAsync();
    Console.WriteLine(JsonSerializer.Serialize(new { count = cases.Count, cases }));
    return;
}

if (args.Length == 2 && args[0] == "--repair-intake-jurisdiction-projection")
{
    EnvFileLoader.LoadFromRepositoryRoot();
    var conn = Environment.GetEnvironmentVariable("WORKFLOW_GOVERNANCE_CONNECTION") ?? throw new InvalidOperationException("Missing C3 connection.");
    var target = new Npgsql.NpgsqlConnectionStringBuilder(conn);
    if (target.Host is not ("localhost" or "127.0.0.1") || target.Database != "state_land_governance") throw new InvalidOperationException("Local development only.");
    await using var context = new WorkflowGovernanceDbContext(new DbContextOptionsBuilder<WorkflowGovernanceDbContext>().UseNpgsql(conn).Options);
    var result = await new StateLandGovernance.WorkflowGovernance.Infrastructure.Repositories.PostgresCaseAssignmentStore(context)
        .RepairDeclaredJurisdictionAsync(Guid.Parse(args[1]));
    Console.WriteLine(JsonSerializer.Serialize(result)); return;
}

// Removes only unexecuted local-development preview revisions created while configuring a case.
// This is deliberately unavailable for approved/executed plans or non-local databases.
if (args.Length == 3 && args[0] == "--collapse-development-workflow-history")
{
    EnvFileLoader.LoadFromRepositoryRoot();
    var conn = Environment.GetEnvironmentVariable("WORKFLOW_GOVERNANCE_CONNECTION") ?? throw new InvalidOperationException("Missing C3 connection.");
    var target = new Npgsql.NpgsqlConnectionStringBuilder(conn);
    if (target.Host is not ("localhost" or "127.0.0.1") || target.Database != "state_land_governance")
        throw new InvalidOperationException("Local development only.");
    var caseId = Guid.Parse(args[1]); var keepPlanId = Guid.Parse(args[2]);
    await using var context = new WorkflowGovernanceDbContext(new DbContextOptionsBuilder<WorkflowGovernanceDbContext>().UseNpgsql(conn).Options);
    var leaseCase = await context.LeaseCases.SingleAsync(x => x.Id == caseId);
    var plans = await context.WorkflowPlans.Where(x => x.LeaseCaseId == caseId).ToListAsync();
    var keep = plans.SingleOrDefault(x => x.Id == keepPlanId) ?? throw new InvalidOperationException("Keep plan was not found for the case.");
    if (leaseCase.ActiveWorkflowPlanId != keepPlanId || keep.Status != "Draft" || keep.ApprovedAt is not null)
        throw new InvalidOperationException("Only the active, unapproved draft may be retained.");
    if (await context.WorkflowExecutions.AnyAsync(x => x.LeaseCaseId == caseId))
        throw new InvalidOperationException("Workflow history cannot be collapsed after execution exists.");
    if (plans.Any(x => x.Id != keepPlanId && (x.ApprovedAt is not null || x.Status is not ("Draft" or "Superseded"))))
        throw new InvalidOperationException("Only unapproved draft/superseded previews may be removed.");
    using var history = JsonDocument.Parse(leaseCase.WorkflowPlanHistoryJson);
    var retained = history.RootElement.EnumerateArray()
        .Where(x => x.GetRawText().Contains(keepPlanId.ToString("D"), StringComparison.OrdinalIgnoreCase)).ToList();
    if (retained.Count != 1) throw new InvalidOperationException("Keep plan is absent or ambiguous in aggregate history.");
    leaseCase.WorkflowPlanHistoryJson = "[" + retained[0].GetRawText() + "]";
    context.WorkflowPlans.RemoveRange(plans.Where(x => x.Id != keepPlanId));
    await context.SaveChangesAsync();
    Console.WriteLine(JsonSerializer.Serialize(new { caseId, retainedPlanId = keepPlanId, removedPreviewCount = plans.Count - 1 }));
    return;
}

// Explicit sourced jurisdiction publication, never a browser grant or a startup seed.
if (args.Length == 2 && args[0] == "--publish-intake-jurisdiction")
{
    EnvFileLoader.LoadFromRepositoryRoot();
    var conn = Environment.GetEnvironmentVariable("WORKFLOW_GOVERNANCE_CONNECTION") ?? throw new InvalidOperationException("Missing C3 connection.");
    var target = new Npgsql.NpgsqlConnectionStringBuilder(conn);
    if (target.Host is not ("localhost" or "127.0.0.1") || target.Database != "state_land_governance")
        throw new InvalidOperationException("Restricted to the intended local development database.");
    var policy = JsonSerializer.Deserialize<StateLandGovernance.WorkflowGovernance.Application.Interfaces.IntakeJurisdictionPolicy>(
        await File.ReadAllTextAsync(args[1]), new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? throw new ArgumentException("Policy required.");
    await using var context = new WorkflowGovernanceDbContext(new DbContextOptionsBuilder<WorkflowGovernanceDbContext>().UseNpgsql(conn).Options);
    await new StateLandGovernance.WorkflowGovernance.Infrastructure.Repositories.PostgresCaseAssignmentStore(context).PublishPolicyAsync(policy);
    Console.WriteLine($"Published intake jurisdiction {policy.Identifier}/{policy.Version}; no case or review altered.");
    return;
}

// Explicit trusted local provisioning command, never invoked at host startup or from a browser.
if (args.Length is not (4 or 6) || args[0] != "--publish-user-project" || !Guid.TryParse(args[3], out var publisher) || publisher == Guid.Empty)
    throw new ArgumentException("Usage: --publish-user-project <reviewed-template-json> <reviewed-routing-policy-json> <actual-development-provisioning-actor-id> [<reviewed-routing-rules-json> <geography-reference-json>]");
EnvFileLoader.LoadFromRepositoryRoot();
var connection = Environment.GetEnvironmentVariable("WORKFLOW_GOVERNANCE_CONNECTION") ?? throw new InvalidOperationException("Missing C3 connection.");
var builder = new Npgsql.NpgsqlConnectionStringBuilder(connection);
var isolatedProof = string.Equals(Environment.GetEnvironmentVariable("C3_PROVISIONING_ALLOW_ISOLATED_DB"), "true", StringComparison.OrdinalIgnoreCase)
    && builder.Database.StartsWith("c3_", StringComparison.OrdinalIgnoreCase);
if (builder.Host is not ("localhost" or "127.0.0.1") || (builder.Database != "state_land_governance" && !isolatedProof))
    throw new InvalidOperationException("This command is restricted to the intended local development database or an explicitly enabled local c3_* isolated proof database.");
var options = new DbContextOptionsBuilder<WorkflowGovernanceDbContext>().UseNpgsql(connection).Options;
await using var db = new WorkflowGovernanceDbContext(options);
using var json = JsonDocument.Parse(await File.ReadAllTextAsync(args[1]));
var root = json.RootElement;
if (root.GetProperty("authorizationKind").GetString() != "UserSpecifiedProjectRequirements")
    throw new InvalidOperationException("Only the explicit user-specified project configuration is accepted.");
var source = root.GetProperty("sourceReference").GetString()!;
var id = new ProposalTemplateId(root.GetProperty("templateId").GetString()!);
var version = root.GetProperty("version").GetString()!;
var requirements = root.GetProperty("requirements").EnumerateArray().Select((r, index) => new ProposalContentRequirement(
    new(r.GetProperty("id").GetString()!), ProposalRequirementKind.Section, r.GetProperty("name").GetString()!,
    r.GetProperty("mandatory").GetBoolean(), id, version, source + "; template page " + r.GetProperty("page").GetInt32(), index + 1,
    r.TryGetProperty("applicability", out var condition) ? condition.GetString() : null)).ToArray();
var template = new ProposalTemplate(id, version, root.GetProperty("name").GetString()!,
    source + $"; provisioning actor {publisher:D} (local development publisher, not an official/statutory approver)", ProposalTemplateStatus.Active, requirements);
var writer = new CompletenessConfigurationWriter(db);
var existing = await new PostgresProposalTemplateProvider(db).GetTemplateAsync(id, version);
if (existing == null) await writer.PublishTemplateAsync(template, publisher);
else if (existing.DefinitionDigest != template.DefinitionDigest) throw new InvalidOperationException("Existing version differs; publish a new version, never overwrite.");
var documentId = root.GetProperty("documentRequirementSetId").GetString()!;
var docs = new[] { new DocumentRequirementSnapshot(new(new Guid("fa430000-0000-4000-8000-000000000001")), new("Proposal"),
    RequirementCriticality.Mandatory, RequirementApplicability.Required, 1, "USER_PROJECT_PROPOSAL_INTAKE",
    "Proposal at intake, supplied user workflow/template. Other role-specific documents remain ongoing fulfillment requirements, not invented intake prerequisites.") };
if (await new PostgresDocumentRequirementProvider(db).GetRequirementSetAsync(documentId, version) == null)
    await writer.PublishDocumentsAsync(documentId, version, template.AuthoritativeSourceReference, publisher, docs);
var routingJson = await File.ReadAllTextAsync(args[2]);
var routing = JsonSerializer.Deserialize<StateLandGovernance.WorkflowGovernance.Application.DTOs.RoutingPolicyDto>(
    routingJson, new JsonSerializerOptions(JsonSerializerDefaults.Web))
    ?? throw new InvalidOperationException("Reviewed routing policy is required.");
routing = routing with { ApprovedByActorId = publisher };
// Optional reviewed rule set: published as a NEW routing policy version (versions are append-only), never over an existing one.
if (args.Length == 6)
{
    var ruleSet = JsonSerializer.Deserialize<StateLandGovernance.WorkflowGovernance.Application.DTOs.RoutingRuleSet>(
        await File.ReadAllTextAsync(args[4]), new JsonSerializerOptions(JsonSerializerDefaults.Web))
        ?? throw new InvalidOperationException("The reviewed routing rule set could not be read.");
    // The area check (GN -> DS -> district -> province) and its recorded source and version come from the geography reference file.
    ruleSet = ruleSet with { Geography = StateLandGovernance.WorkflowGovernance.Application.Commands.GeographyReference.Parse(await File.ReadAllTextAsync(args[5])) };
    routing = StateLandGovernance.WorkflowGovernance.Application.Commands.RoutingRuleSetMerger.Apply(routing, ruleSet);
}
var routingStore = new PostgresWorkflowPlanningStore(db);
var existingRouting = (await routingStore.GetPoliciesAsync(default))
    .SingleOrDefault(p => p.Identifier == routing.Identifier && p.Version == routing.Version);
if (existingRouting is null) await routingStore.PublishPolicyAsync(routing, default);
else
{
    var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
    var comparableExisting = JsonSerializer.Serialize(existingRouting with { ApprovedByActorId = publisher }, jsonOptions);
    var comparableRequested = JsonSerializer.Serialize(routing, jsonOptions);
    if (!string.Equals(comparableExisting, comparableRequested, StringComparison.Ordinal))
        throw new InvalidOperationException("Existing routing policy version differs; publish a new version, never overwrite.");
}
Console.WriteLine(JsonSerializer.Serialize(new { authorizationKind = "UserSpecifiedProjectRequirements", templateId = id.Value,
    version, requirementCount = requirements.Length, definitionDigest = template.DefinitionDigest,
    provisioningActorId = publisher, documentRequirementSetId = documentId,
    routingPolicy = new { routing.Identifier, routing.Version }, officialApprovalClaimed = false, runtimeSeedsInstalled = false }));
