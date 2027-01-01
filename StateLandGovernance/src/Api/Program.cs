using StateLandGovernance.GovernanceIntelligence.Application.RegulatoryReports;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi.Models;
using StateLandGovernance.Api.Observability;
using StateLandGovernance.Api.Identity;
using StateLandGovernance.Api.Security;
using StateLandGovernance.BuildingBlocks.DependencyInjection;
using StateLandGovernance.BuildingBlocks.Observability;
using StateLandGovernance.GovernanceIntelligence.Application.Commands;
using StateLandGovernance.GovernanceIntelligence.Application.Interfaces;
using StateLandGovernance.GovernanceIntelligence.Domain.Services;
using StateLandGovernance.GovernanceIntelligence.Infrastructure.DependencyInjection;
using StateLandGovernance.GovernanceIntelligence.Infrastructure.Persistence;
using StateLandGovernance.LandIntelligence.Application.Interfaces;
using StateLandGovernance.LandIntelligence.Infrastructure.DependencyInjection;
using StateLandGovernance.LandIntelligence.Infrastructure.Persistence;
using StateLandGovernance.LandIntelligence.Presentation;
using StateLandGovernance.LandIntelligence.Presentation.DependencyInjection;
using StateLandGovernance.LandIntelligence.Presentation.Security;
using StateLandGovernance.Shared.Infrastructure.Configuration;
using StateLandGovernance.WorkflowGovernance.Application;
using StateLandGovernance.WorkflowGovernance.Infrastructure;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Persistence;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Integrations;
using StateLandGovernance.WorkflowGovernance.Presentation;
using StateLandGovernance.WorkflowGovernance.Presentation.Security;
using StateLandGovernance.LeaseFileWorkspace.Infrastructure.DependencyInjection;
using StateLandGovernance.LeaseFileWorkspace.Presentation.DependencyInjection;

EnvFileLoader.LoadFromRepositoryRoot();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(
        "GovernanceCaseReviewer",
        policy => policy
            .RequireAuthenticatedUser()
            .RequireRole("Officer", "ComplianceOfficer", "LandOfficer")
            .RequireClaim("authority_case_id")
            .RequireClaim("capability", "CaseWorkspaceReviewer")
    );
});

if (args.Contains("--setup-demo-accounts", StringComparer.Ordinal))
{
    await PortalAccountStore.SetupAsync(
        builder.Configuration,
        builder.Environment,
        builder.Environment.ContentRootPath
    );

    return;
}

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

if (
    builder.Configuration.GetValue<bool>("PortalAuthentication:Enabled")
    || (
        builder.Environment.IsDevelopment()
        && builder.Configuration.GetValue<bool>(
            "LocalDevelopmentSignIn:Enabled"
        )
    )
)
{
    await PortalAccountStore.LoadAsync(builder.Configuration);
}

var isOcrDemoEnabled =
    builder.Environment.IsDevelopment()
    && builder.Configuration.GetValue<bool>(
        "WorkflowGovernance:OcrDemo:Enabled",
        false
    );

builder.Services.AddBuildingBlocks();

var workflowConn =
    Environment.GetEnvironmentVariable("WORKFLOW_GOVERNANCE_CONNECTION")
    ?? Environment.GetEnvironmentVariable("LAND_INTELLIGENCE_CONNECTION");

if (!string.IsNullOrWhiteSpace(workflowConn))
{
    builder.Services.AddWorkflowGovernancePostgresPersistence(workflowConn);
}

builder.Services
    .AddWorkflowGovernanceApplication()
    .AddWorkflowGovernanceInfrastructure(builder.Environment)
    .AddWorkflowGovernancePresentation(builder.Configuration);

builder.Services.Configure<StateLandGovernance.WorkflowGovernance.Infrastructure.Integrations.CaseScreeningOptions>(
    builder.Configuration.GetSection("CaseScreening"));

// Governed applicant intake and officer re-analysis are operational C3 paths.
// Their storage/OCR services must not depend on the optional diagnostic demo flag.
builder.Services
    .AddWorkflowGovernanceLocalDocumentStorage(builder.Configuration)
    .AddWorkflowGovernanceDocumentIntelligence(builder.Configuration);

var governanceConn =
    Environment.GetEnvironmentVariable("GOVERNANCE_INTELLIGENCE_CONNECTION")
    ?? builder.Configuration.GetConnectionString(
        "GovernanceIntelligenceConnection"
    )
    ?? workflowConn;

if (!string.IsNullOrWhiteSpace(governanceConn))
{
    builder.Configuration[
        "ConnectionStrings:GovernanceIntelligenceConnection"
    ] = governanceConn;
}

builder.Services.AddSingleton<
    IRegulatoryComplianceEngine,
    RegulatoryComplianceEngine
>();

builder.Services.AddSingleton<
    IRegulatoryRuleProvider,
    InMemoryRegulatoryRuleProvider
>();

builder.Services.AddGovernanceIntelligenceInfrastructure(
    builder.Configuration,
    builder.Environment
);

builder.Services.Configure<DevelopmentRegulatoryReportReadOptions>(
    builder.Configuration.GetSection(
        "GovernanceIntelligence:IndependentRegulatoryRead"
    )
);

builder.Services.Replace(
    ServiceDescriptor.Scoped<
        IIndependentRegulatoryReadAssignments,
        DevelopmentRegulatoryReportAssignments
    >()
);

builder.Services.AddTransient<EvaluateComplianceCommandHandler>();
builder.Services.AddGovernanceConflictDetection();
builder.Services.AddExplainableGovernanceEngine();
builder.Services.AddEarlyGovernanceScreening();
builder.Services.AddLeaseApprovalTimingMonitoring();
builder.Services.AddGovernanceScreeningOrchestration();

// Disambiguate Component4ScreeningGateway constructor registration
// for Microsoft DI.
builder.Services.RemoveAll<
    StateLandGovernance.WorkflowGovernance.Application.Interfaces.IComponent4ScreeningGateway
>();

builder.Services.AddScoped<
    StateLandGovernance.WorkflowGovernance.Application.Interfaces.IComponent4ScreeningGateway
>(sp =>
    new StateLandGovernance.WorkflowGovernance.Infrastructure.Integrations.Component4ScreeningGateway(
        sp.GetRequiredService<EvaluateComplianceCommandHandler>(),
        sp.GetRequiredService<
            StateLandGovernance.WorkflowGovernance.Application.Interfaces.ILeaseCaseRepository
        >(),
        sp.GetRequiredService<
            StateLandGovernance.WorkflowGovernance.Application.Interfaces.ICommandHandler<
                StateLandGovernance.WorkflowGovernance.Application.Commands.RecordScreeningResultCommand,
                StateLandGovernance.WorkflowGovernance.Application.DTOs.ScreeningResultDto
            >
        >(),
        sp.GetService<TimeProvider>(),
        sp.GetService<
            ILogger<
                StateLandGovernance.WorkflowGovernance.Infrastructure.Integrations.Component4ScreeningGateway
            >
        >()
    )
);

// Development-only policy. Identity:AllowedOrigins (default http://localhost:3000) is merged in so a second web
// origin, e.g. a worktree build on :3001, can be tested by setting Identity__AllowedOrigins__0 on that API process only.
var developmentOrigins = new[]
{
    "http://localhost:3000",
    "http://127.0.0.1:3000",
    "http://localhost:3002",
    "http://127.0.0.1:3002",
    "http://localhost:5173",
    "http://127.0.0.1:5173",
}
    .Concat(builder.Configuration.GetSection("Identity:AllowedOrigins").Get<string[]>() ?? [])
    .Distinct(StringComparer.Ordinal)
    .ToArray();

builder.Services.AddCors(options =>
{
    options.AddPolicy(
        "DevelopmentFrontend",
        policy => policy
            .WithOrigins(developmentOrigins)
            .WithExposedHeaders("X-Correlation-ID")
            .AllowAnyHeader()
            .AllowAnyMethod()
    );
});

builder.Services.AddControllers();

builder.Services.AddLandIntelligenceInfrastructure(builder.Configuration);
builder.Services.AddLandIntelligencePresentation();
builder.Services.AddLandIntelligenceAuthentication(
    builder.Configuration,
    builder.Environment
);

// Standard login (Identity:Mode = Legacy | Dual | Standard). Legacy, the default, changes nothing.
builder.Services.AddIdentityHost(builder.Configuration);

builder.Services.AddScoped<
    StateLandGovernance.WorkflowGovernance.Application.Interfaces.IIntakeAssignmentDirectory,
    IntakeAssignmentDirectory
>();

builder.Services.AddTransient<PlatformPermissionClaimsTransformation>();
builder.Services.AddTransient<WorkflowAssignmentClaimsTransformation>();
builder.Services.AddTransient<IClaimsTransformation>(sp => new ChainedClaimsTransformation(
[
    sp.GetRequiredService<PlatformPermissionClaimsTransformation>(),
    sp.GetRequiredService<WorkflowAssignmentClaimsTransformation>(),
]));

builder.Services.AddSingleton<DevelopmentAccounts>();
builder.Services.AddScoped<UploadedCaseResearchScenarios>();

builder.Services.AddScoped<
    StateLandGovernance.WorkflowGovernance.Application.Interfaces.IDevelopmentRegulatoryInputSource,
    DevelopmentRegulatoryInputSource
>();

builder.Services.AddScoped<DevelopmentSpatialInputProvider>();

builder.Services.AddScoped<
    IDevelopmentSpatialInputProvider,
    UploadedCaseDevelopmentSpatial
>();

builder.Services.AddHttpContextAccessor();

builder.Services.AddScoped<
    IRegulatoryCaseBindingValidator,
    RegulatoryCaseBindingValidator
>();

builder.Services.AddScoped<
    StateLandGovernance.GovernanceIntelligence.Application.Complaints.IComplaintReferenceAccess,
    ComplaintReferenceAccess
>();

builder.Services.AddScoped<
    StateLandGovernance.GovernanceIntelligence.Application.Complaints.IComplaintOfficerDirectory,
    CentralComplaintDirectory
>();

builder.Services.AddScoped<
    StateLandGovernance.GovernanceIntelligence.Application.Complaints.IComplaintCentralGrantSource,
    CentralComplaintGrantFile
>();

builder.Services.Configure<CommissionerReportReadOptions>(
    builder.Configuration.GetSection(
        "GovernanceIntelligence:CommissionerReportReads"
    )
);

builder.Services.AddScoped(
    sp => sp.GetRequiredService<
        IOptionsSnapshot<CommissionerReportReadOptions>
    >().Value
);

builder.Services.AddScoped<
    ICommissionerReportGrantSource,
    CommissionerReportGrantFile
>();

builder.Services.AddScoped<
    ICommissionerReportReadAccess,
    CommissionerReportReadAccess
>();

builder.Services.AddScoped<
    StateLandGovernance.GovernanceIntelligence.Application.Complaints.IComplaintActorContext,
    ComplaintHttpActor
>();

builder.Services.AddScoped<PortalResearchEvidence>();
builder.Services.AddScoped<C1ResearchScreeningEvidence>();
builder.Services.AddScoped<
    StateLandGovernance.WorkflowGovernance.Application.Interfaces.IScreeningEvidenceProvider,
    OfficerReviewedScreeningEvidence
>();

builder.Services.AddScoped<
    StateLandGovernance.GovernanceIntelligence.Application.Screening.Interfaces.IApprovedScreeningPolicySource,
    PortalResearchPolicy
>();

builder.Services.PostConfigure<JwtBearerOptions>(
    JwtBearerDefaults.AuthenticationScheme,
    options =>
    {
        options.Events ??= new JwtBearerEvents();

        var previous = options.Events.OnTokenValidated;

        options.Events.OnTokenValidated = async context =>
        {
            if (previous != null)
            {
                await previous(context);
            }

            // Standard-login sessions are validated by the identity hook registered before this one.
            if (
                context.Principal?.HasClaim(c => c.Type == "identity_session") == true
                && context.HttpContext.RequestServices
                    .GetRequiredService<IOptions<StateLandGovernance.Identity.Services.IdentityOptions>>()
                    .Value.Mode != StateLandGovernance.Identity.Services.IdentityMode.Legacy
            )
            {
                return;
            }

            if (
                context.Principal == null
                || !context.HttpContext.RequestServices
                    .GetRequiredService<DevelopmentAccounts>()
                    .Validate(context.HttpContext, context.Principal)
            )
            {
                context.Fail(
                    "Local development session is disabled, expired or revoked."
                );
            }
        };
    }
);

builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc(
        "all",
        new OpenApiInfo
        {
            Title =
                "State Land Governance — All Platform Services (Unified)",
            Version = "v1",
            Description =
                "Unified interactive API surface capturing all platform services: "
                + "Land Intelligence (C1), Workflow Governance (C3), and "
                + "AI Governance Intelligence (C4)."
        }
    );

    options.SwaggerDoc(
        "governance-intelligence",
        new OpenApiInfo
        {
            Title =
                "State Land Governance — Component 4 Governance Intelligence API",
            Version = "v1",
            Description =
                "AI-driven regulatory compliance, conflict detection, early "
                + "governance screening, risk assessment, explanation, and "
                + "consensus verification."
        }
    );

    options.SwaggerDoc(
        LandIntelligenceApiGroups.External,
        new OpenApiInfo
        {
            Title =
                "State Land Governance — Component 1 External Read API",
            Version = "v1",
            Description =
                "Read-only REST contract for external platform modules: "
                + "land parcel queries, search, spatial constraints, knowledge "
                + "graph relationships, and explainable recommendations."
        }
    );

    options.SwaggerDoc(
        LandIntelligenceApiGroups.Internal,
        new OpenApiInfo
        {
            Title =
                "State Land Governance — Component 1 Internal Maintenance API",
            Version = "v1",
            Description =
                "Component 1 parcel persistence endpoints. Not for consumption "
                + "by external platform modules."
        }
    );

    if (isOcrDemoEnabled)
    {
        options.SwaggerDoc(
            "workflow-governance",
            new OpenApiInfo
            {
                Title =
                    "State Land Governance — Component 3 Workflow Governance API",
                Version = "v1",
                Description =
                    "Component 3 workflow governance, document intake, and "
                    + "OCR intelligence demonstration endpoints."
            }
        );
    }

    options.DocInclusionPredicate(
        (documentName, apiDescription) =>
        {
            if (
                string.Equals(
                    documentName,
                    "all",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                return true;
            }

            return string.Equals(
                apiDescription.GroupName,
                documentName,
                StringComparison.OrdinalIgnoreCase
            );
        }
    );
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();

    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint(
            "/swagger/all/swagger.json",
            "All Platform Services (Unified) v1"
        );

        options.SwaggerEndpoint(
            "/swagger/governance-intelligence/swagger.json",
            "Component 4 — Governance Intelligence API v1"
        );

        options.SwaggerEndpoint(
            $"/swagger/{LandIntelligenceApiGroups.External}/swagger.json",
            "Land Intelligence External Read API v1"
        );

        options.SwaggerEndpoint(
            $"/swagger/{LandIntelligenceApiGroups.Internal}/swagger.json",
            "Land Intelligence Internal API v1"
        );

        if (isOcrDemoEnabled)
        {
            options.SwaggerEndpoint(
                "/swagger/workflow-governance/swagger.json",
                "Workflow Governance API v1"
            );
        }
    });

    if (isOcrDemoEnabled)
    {
        var docOpt = app.Services
            .GetService<IOptions<DocumentIntelligenceOptions>>()
            ?.Value;

        if (docOpt != null)
        {
            app.Logger.LogInformation(
                "[WorkflowGovernance] DocumentIntelligence configured with "
                    + "BaseUrl: {BaseUrl}, RequestTimeoutSeconds: {Timeout}s",
                docOpt.BaseUrl,
                docOpt.RequestTimeoutSeconds
            );
        }
    }
}

app.Use(async (context, next) =>
{
    var reference =
        System.Diagnostics.Activity.Current?.Id
        ?? context.TraceIdentifier;

    context.Response.OnStarting(() =>
    {
        context.Response.Headers["X-Correlation-ID"] = reference;
        return Task.CompletedTask;
    });

    using var scope = app.Logger.BeginScope(
        new Dictionary<string, object>
        {
            ["ErrorReference"] = reference
        }
    );

    await next(context);

    if (context.Response.StatusCode >= 500)
    {
        app.Logger.LogError(
            "Request failed with status {Status}; "
                + "error reference {ErrorReference}",
            context.Response.StatusCode,
            reference
        );
    }
});

app.UseLandIntelligenceExceptionHandling();

app.UseRouting();

if (app.Environment.IsDevelopment())
{
    app.UseCors("DevelopmentFrontend");
}

app.Use(async (context, next) =>
{
    var accounts = context.RequestServices
        .GetRequiredService<DevelopmentAccounts>();

    if (accounts.Enabled)
    {
        // Block the legacy LI session mint only when the portal auth server is enabled.
        // LocalDevelopmentSignIn still needs research-demo sessions for Land Intelligence.
        if (
            context.RequestServices
                .GetRequiredService<IConfiguration>()
                .GetValue<bool>("PortalAuthentication:Enabled")
            && context.Request.Path.Equals(
                "/api/v1/land/auth/session",
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            context.Response.StatusCode = 404;
            return;
        }

        // C3 has its own Development-only, loopback-only header authentication
        // below. Preserve those explicit headers only for Workflow Governance;
        // all other APIs keep the local-account anti-spoofing behavior.
        if (!context.Request.Path.StartsWithSegments("/api/workflow-governance"))
        {
            context.Request.Headers.Remove("X-Actor-Role");
            context.Request.Headers.Remove("X-Actor-Id");
        }
    }

    await next(context);
});

// Identity:Mode=Standard only: strips spoofable actor headers and blocks the development sign-in routes.
app.UseStandardIdentityHardening();

app.UseAuthentication();
app.UseStandardIdentityAuthenticationGuards();

if (app.Environment.IsDevelopment())
{
    app.Use(async (context, next) =>
    {
        if (context.User?.Identity?.IsAuthenticated != true &&
            context.Connection.RemoteIpAddress is { } ip &&
            System.Net.IPAddress.IsLoopback(ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip))
        {
            var roleHeader = context.Request.Headers["X-Actor-Role"].FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(roleHeader))
            {
                var actorHeader = context.Request.Headers["X-Actor-Id"].FirstOrDefault();
                if (Guid.TryParse(actorHeader, out var actorId))
                {
                    var claims = new System.Collections.Generic.List<System.Security.Claims.Claim>
                    {
                        new(System.Security.Claims.ClaimTypes.NameIdentifier, actorId.ToString("D")),
                        new("sub", actorId.ToString("D")),
                        new(System.Security.Claims.ClaimTypes.Role, roleHeader),
                        new("exp", DateTimeOffset.UtcNow.AddYears(1).ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture))
                    };
                    if (string.Equals(roleHeader, "Officer", StringComparison.OrdinalIgnoreCase))
                    {
                        claims.Add(new(System.Security.Claims.ClaimTypes.Role, "land_intelligence_officer"));
                    }
                    var identity = new System.Security.Claims.ClaimsIdentity(claims, "LocalDevelopmentHeaderAuth");
                    context.User = new System.Security.Claims.ClaimsPrincipal(identity);

                    var transformer = context.RequestServices.GetService<Microsoft.AspNetCore.Authentication.IClaimsTransformation>();
                    if (transformer != null)
                    {
                        context.User = await transformer.TransformAsync(context.User);
                    }
                }
            }
        }
        await next(context);
    });
}
app.UseLandIntelligenceCallerContext();
app.UseAuthorization();

app.UseMiddleware<PrometheusMetricsMiddleware>();

app.MapControllers();

app.MapGet(
    "/health",
    () =>
        Results.Ok(
            new
            {
                status = "Healthy",
                service = "StateLandGovernance.Api",
                dataMode = "Live"
            }
        )
);

app.MapGet(
    "/metrics",
    (PrometheusMetricsRegistry metrics) =>
        Results.Text(
            metrics.Render(),
            "text/plain; version=0.0.4; charset=utf-8"
        )
);

app.Run();

public partial class Program;