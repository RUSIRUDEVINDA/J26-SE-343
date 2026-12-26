using StateLandGovernance.BuildingBlocks.DependencyInjection;
using StateLandGovernance.WorkflowGovernance.Application;
using StateLandGovernance.WorkflowGovernance.Infrastructure;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Integrations;
using StateLandGovernance.WorkflowGovernance.Presentation;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StateLandGovernance.GovernanceIntelligence.Application.Commands;
using StateLandGovernance.GovernanceIntelligence.Application.Interfaces;
using StateLandGovernance.GovernanceIntelligence.Domain.Services;
using StateLandGovernance.GovernanceIntelligence.Infrastructure.Persistence;
using StateLandGovernance.GovernanceIntelligence.Infrastructure.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;
using StateLandGovernance.LandIntelligence.Infrastructure.DependencyInjection;
using StateLandGovernance.LandIntelligence.Infrastructure.Persistence;
using StateLandGovernance.LandIntelligence.Presentation;
using StateLandGovernance.LandIntelligence.Presentation.DependencyInjection;
using StateLandGovernance.LandIntelligence.Presentation.Security;
using StateLandGovernance.Shared.Infrastructure.Configuration;
using StateLandGovernance.Api.Observability;
using StateLandGovernance.BuildingBlocks.Observability;

EnvFileLoader.LoadFromRepositoryRoot();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
builder.Services.AddSingleton<StateLandGovernance.LeaseFeasibility.Application.Proposals.IProposalReferenceRetriever,
    StateLandGovernance.LeaseFeasibility.Infrastructure.Proposals.ReviewedProposalReferenceRetriever>();
builder.Services.AddHttpClient<StateLandGovernance.LeaseFeasibility.Application.Proposals.IProposalNarrativeGenerator,
    StateLandGovernance.LeaseFeasibility.Infrastructure.Proposals.OpenAiProposalNarrativeGenerator>(client => client.Timeout = TimeSpan.FromSeconds(120));
builder.Services.AddTransient<StateLandGovernance.LeaseFeasibility.Application.Commands.GenerateLeaseProposalCommandHandler>();
builder.Services.AddSingleton<StateLandGovernance.LeaseFeasibility.Application.Interfaces.IFinancialWorkspaceStore>(services =>
    new StateLandGovernance.LeaseFeasibility.Infrastructure.Persistence.SqliteFinancialWorkspaceStore(services.GetRequiredService<IConfiguration>()));

// The document review flow can run locally without the other modules' databases.
if (builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("FinancialDocumentsOnly"))
{
    builder.Services.AddControllers().ConfigureApplicationPartManager(manager =>
        manager.FeatureProviders.Add(new StateLandGovernance.Api.Controllers.FinancialControllerFeatureProvider()));
    builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
        .WithOrigins("http://localhost:3000", "http://127.0.0.1:3000",
            "http://localhost:3002", "http://127.0.0.1:3002").AllowAnyHeader().AllowAnyMethod()));
    var financialApp = builder.Build();
    financialApp.UseCors();
    financialApp.MapControllers();
    financialApp.Run();
    return;
}

var isOcrDemoEnabled = builder.Environment.IsDevelopment()
    && builder.Configuration.GetValue<bool>("WorkflowGovernance:OcrDemo:Enabled", false);

builder.Services.AddBuildingBlocks();

var workflowConn = Environment.GetEnvironmentVariable("WORKFLOW_GOVERNANCE_CONNECTION")
    ?? Environment.GetEnvironmentVariable("LAND_INTELLIGENCE_CONNECTION");

if (!string.IsNullOrWhiteSpace(workflowConn))
{
    builder.Services.AddWorkflowGovernancePostgresPersistence(workflowConn);
}

builder.Services
    .AddWorkflowGovernanceApplication()
    .AddWorkflowGovernanceInfrastructure(builder.Environment)
    .AddWorkflowGovernancePresentation(builder.Configuration);

if (isOcrDemoEnabled)
{
    builder.Services
        .AddWorkflowGovernanceLocalDocumentStorage(builder.Configuration)
        .AddWorkflowGovernanceDocumentIntelligence(builder.Configuration);
}

var governanceConn = Environment.GetEnvironmentVariable("GOVERNANCE_INTELLIGENCE_CONNECTION")
    ?? builder.Configuration.GetConnectionString("GovernanceIntelligenceConnection")
    ?? workflowConn;

if (!string.IsNullOrWhiteSpace(governanceConn))
{
    builder.Configuration["ConnectionStrings:GovernanceIntelligenceConnection"] = governanceConn;
}

builder.Services.AddSingleton<IRegulatoryComplianceEngine, RegulatoryComplianceEngine>();
builder.Services.AddSingleton<IRegulatoryRuleProvider, InMemoryRegulatoryRuleProvider>();
builder.Services.AddGovernanceIntelligenceInfrastructure(builder.Configuration, builder.Environment);
builder.Services.AddTransient<EvaluateComplianceCommandHandler>();
builder.Services.AddGovernanceConflictDetection();
builder.Services.AddGovernanceRiskIntelligence();
builder.Services.AddExplainableGovernanceEngine();
builder.Services.AddGovernanceConsensusEngine();
builder.Services.AddConditionalGovernanceVerification();
builder.Services.AddEarlyGovernanceScreening();
builder.Services.AddLeaseApprovalTimingMonitoring();
builder.Services.AddGovernanceScreeningOrchestration();

// Disambiguate Component4ScreeningGateway constructor registration for Microsoft DI
builder.Services.RemoveAll<StateLandGovernance.WorkflowGovernance.Application.Interfaces.IComponent4ScreeningGateway>();
builder.Services.AddScoped<StateLandGovernance.WorkflowGovernance.Application.Interfaces.IComponent4ScreeningGateway>(sp =>
    new StateLandGovernance.WorkflowGovernance.Infrastructure.Integrations.Component4ScreeningGateway(
        sp.GetRequiredService<EvaluateComplianceCommandHandler>(),
        sp.GetRequiredService<StateLandGovernance.WorkflowGovernance.Application.Interfaces.ILeaseCaseRepository>(),
        sp.GetRequiredService<StateLandGovernance.WorkflowGovernance.Application.Interfaces.ICommandHandler<StateLandGovernance.WorkflowGovernance.Application.Commands.RecordScreeningResultCommand, StateLandGovernance.WorkflowGovernance.Application.DTOs.ScreeningResultDto>>(),
        sp.GetService<TimeProvider>(),
        sp.GetService<Microsoft.Extensions.Logging.ILogger<StateLandGovernance.WorkflowGovernance.Infrastructure.Integrations.Component4ScreeningGateway>>()));

builder.Services.AddCors(options =>
{
    options.AddPolicy(
        "DevelopmentFrontend",
        policy => policy
            .WithOrigins(
                "http://localhost:3000",
                "http://127.0.0.1:3000",
                "http://localhost:3002",
                "http://127.0.0.1:3002",
                "http://localhost:5173",
                "http://127.0.0.1:5173")
            .AllowAnyHeader()
            .AllowAnyMethod());
});

builder.Services.AddControllers();
builder.Services.AddLandIntelligenceInfrastructure(builder.Configuration);
builder.Services.AddLandIntelligencePresentation();
builder.Services.AddLandIntelligenceAuthentication(builder.Configuration, builder.Environment);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("all", new OpenApiInfo
    {
        Title = "State Land Governance — All Platform Services (Unified)",
        Version = "v1",
        Description =
            "Unified interactive API surface capturing all platform services: Land Intelligence (C1), Workflow Governance (C3), and AI Governance Intelligence (C4)."
    });

    options.SwaggerDoc("governance-intelligence", new OpenApiInfo
    {
        Title = "State Land Governance — Component 4 Governance Intelligence API",
        Version = "v1",
        Description =
            "AI-driven regulatory compliance, conflict detection, early governance screening, risk assessment, explanation, and consensus verification."
    });

    options.SwaggerDoc(LandIntelligenceApiGroups.External, new OpenApiInfo
    {
        Title = "State Land Governance — Component 1 External Read API",
        Version = "v1",
        Description =
            "Read-only REST contract for external platform modules: land parcel queries, search, spatial constraints, knowledge graph relationships, and explainable recommendations."
    });

    options.SwaggerDoc(LandIntelligenceApiGroups.Internal, new OpenApiInfo
    {
        Title = "State Land Governance — Component 1 Internal Maintenance API",
        Version = "v1",
        Description =
            "Component 1 parcel persistence endpoints. Not for consumption by external platform modules."
    });

    if (isOcrDemoEnabled)
    {
        options.SwaggerDoc("workflow-governance", new OpenApiInfo
        {
            Title = "State Land Governance — Component 3 Workflow Governance API",
            Version = "v1",
            Description =
                "Component 3 workflow governance, document intake, and OCR intelligence demonstration endpoints."
        });
    }

    options.DocInclusionPredicate((documentName, apiDescription) =>
    {
        if (string.Equals(documentName, "all", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return string.Equals(apiDescription.GroupName, documentName, StringComparison.OrdinalIgnoreCase);
    });
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint(
            "/swagger/all/swagger.json",
            "All Platform Services (Unified) v1");
        options.SwaggerEndpoint(
            "/swagger/governance-intelligence/swagger.json",
            "Component 4 — Governance Intelligence API v1");
        options.SwaggerEndpoint(
            $"/swagger/{LandIntelligenceApiGroups.External}/swagger.json",
            "Land Intelligence External Read API v1");
        options.SwaggerEndpoint(
            $"/swagger/{LandIntelligenceApiGroups.Internal}/swagger.json",
            "Land Intelligence Internal API v1");

        if (isOcrDemoEnabled)
        {
            options.SwaggerEndpoint(
                "/swagger/workflow-governance/swagger.json",
                "Workflow Governance API v1");
        }
    });

    if (isOcrDemoEnabled)
    {
        var docOpt = app.Services.GetService<IOptions<DocumentIntelligenceOptions>>()?.Value;
        if (docOpt != null)
        {
            app.Logger.LogInformation(
                "[WorkflowGovernance] DocumentIntelligence configured with BaseUrl: {BaseUrl}, RequestTimeoutSeconds: {Timeout}s",
                docOpt.BaseUrl,
                docOpt.RequestTimeoutSeconds);
        }
    }

    try
    {
        using var scope = app.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetService<LandIntelligenceDbContext>();
        if (dbContext != null && dbContext.Database.CanConnect())
        {
            dbContext.Database.Migrate();
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[Development] LandIntelligence migration skipped: {ex.Message}");
    }
}
else
{
    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<LandIntelligenceDbContext>();
    dbContext.Database.Migrate();
}

app.UseLandIntelligenceCallerContext();
app.UseLandIntelligenceExceptionHandling();

app.UseRouting();
app.UseMiddleware<PrometheusMetricsMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseCors("DevelopmentFrontend");
}

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapGet("/health", () => Results.Ok(new
{
    status = "Healthy",
    service = "StateLandGovernance.Api",
    dataMode = "Live"
}));
app.MapGet("/metrics", (PrometheusMetricsRegistry metrics) =>
    Results.Text(metrics.Render(), "text/plain; version=0.0.4; charset=utf-8"));

app.Run();

// Expose Program for WebApplicationFactory-based tests.
public partial class Program;
