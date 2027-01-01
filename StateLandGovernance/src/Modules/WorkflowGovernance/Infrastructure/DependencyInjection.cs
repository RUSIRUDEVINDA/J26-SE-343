namespace StateLandGovernance.WorkflowGovernance.Infrastructure;

using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StateLandGovernance.BuildingBlocks.CQRS;
using StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;
using StateLandGovernance.WorkflowGovernance.Application.Interfaces;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Integrations;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Persistence;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Repositories;

public static class DependencyInjection
{
    /// <summary>
    /// Registers WorkflowGovernance infrastructure.
    /// In-memory lease-case persistence is allowed only for Development and Testing —
    /// it is not durable and must not be used as a silent production substitute.
    /// </summary>
    public static IServiceCollection AddWorkflowGovernanceInfrastructure(
        this IServiceCollection services,
        IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        return services.AddWorkflowGovernanceInfrastructure(
            allowInMemoryLeasePersistence: environment.IsDevelopment()
                || environment.IsEnvironment("Testing"));
    }

    /// <summary>
    /// Explicit overload for unit tests and hosts that already decided whether
    /// volatile lease-case storage is acceptable.
    /// </summary>
    public static IServiceCollection AddWorkflowGovernanceInfrastructure(
        this IServiceCollection services,
        bool allowInMemoryLeasePersistence)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddOptions<CaseScreeningOptions>();
        services.TryAddScoped<IScreeningInputRefresh, Services.ScreeningInputRefresh>();
        services.TryAddScoped<IDevelopmentSpatialInputProvider, DevelopmentSpatialInputProvider>();
        services.TryAddScoped<IScreeningEvidenceProvider, UnavailableScreeningEvidenceProvider>();
        services.TryAddScoped<IWorkflowPlanningStore, UnavailableWorkflowPlanningStore>();
        services.TryAddScoped<IWorkflowExecutionStore, UnavailableWorkflowExecutionStore>();
        services.TryAddScoped<IWorkflowInboxReader, UnavailableWorkflowInboxReader>();
        services.TryAddScoped<IGovernedHandoffTransport, UnavailableGovernedHandoffTransport>();
        services.TryAddScoped<IHumanEvidencePageReader, UnavailableHumanEvidencePageReader>();
        services.TryAddScoped<IPostWorkflowAssessmentGateway>(sp => new Component4PostWorkflowAssessmentGateway(
            sp.GetService<StateLandGovernance.GovernanceIntelligence.Application.Commands.AssessWorkflowAnomalyCommandHandler>(),
            sp.GetService<IHostEnvironment>()));
        services.AddHttpClient<IConsolidatedCaseScreeningAdapter, ConsolidatedCaseScreeningAdapter>(client =>
            client.Timeout = TimeSpan.FromSeconds(5));
        services.AddHttpClient<IParcelDirectory, C1ParcelDirectory>(client => client.Timeout = TimeSpan.FromSeconds(5));
        // Which of the 24 NPD rules apply. Default: all apply (development assumption, pending confirmation by Mr. T. Galappaththi).
        // WorkflowGovernance:Screening:RuleApplicabilityPath may point at a JSON file such as docs/configuration/pending-approval/npd-rule-applicability.json.
        services.TryAddSingleton(sp =>
        {
            var config = sp.GetService<Microsoft.Extensions.Configuration.IConfiguration>();
            var path = config?["WorkflowGovernance:Screening:RuleApplicabilityPath"];
            // Proof mode only: C3_SCREENING_APPLICABILITY_PROFILE=demo loads the demo file. A missing demo file is a startup error, never a silent fall back.
            if (string.Equals(Environment.GetEnvironmentVariable("C3_SCREENING_APPLICABILITY_PROFILE"), "demo", StringComparison.OrdinalIgnoreCase))
            {
                var demo = FindUp("docs/configuration/pending-approval/npd-rule-applicability.demo.json")
                    ?? throw new InvalidOperationException("C3_SCREENING_APPLICABILITY_PROFILE=demo but npd-rule-applicability.demo.json was not found.");
                return StateLandGovernance.WorkflowGovernance.Application.Screening.ScreeningRuleApplicability.FromJson(File.ReadAllText(demo));
            }
            return StateLandGovernance.WorkflowGovernance.Application.Screening.ScreeningRuleApplicability.FromJson(
                !string.IsNullOrWhiteSpace(path) && File.Exists(path) ? File.ReadAllText(path) : null);
        });
        // Development assumption, pending owner confirmation: off unless C3_ROUTING_ALLOW_DEVELOPMENT_DATASET=true (or WorkflowGovernance:Routing:AllowDevelopmentDataset).
        services.TryAddSingleton(sp => new StateLandGovernance.WorkflowGovernance.Application.Commands.RoutingProvenanceOptions(
            string.Equals(Environment.GetEnvironmentVariable("C3_ROUTING_ALLOW_DEVELOPMENT_DATASET"), "true", StringComparison.OrdinalIgnoreCase)
            || string.Equals(sp.GetService<Microsoft.Extensions.Configuration.IConfiguration>()?["WorkflowGovernance:Routing:AllowDevelopmentDataset"], "true", StringComparison.OrdinalIgnoreCase)));
        services.AddScoped<IWorkflowInstanceRepository, WorkflowInstanceRepository>();
        services.TryAddScoped<IComponent4ScreeningGateway>(sp =>
            new Component4ScreeningGateway(
                sp,
                sp.GetRequiredService<ILeaseCaseRepository>(),
                sp.GetRequiredService<ICommandHandler<RecordScreeningResultCommand, ScreeningResultDto>>(),
                sp.GetService<TimeProvider>() ?? TimeProvider.System,
                sp.GetService<ILogger<Component4ScreeningGateway>>()));

        if (!allowInMemoryLeasePersistence)
        {
            var hasLeaseCaseRepo = services.Any(d => d.ServiceType == typeof(ILeaseCaseRepository));
            var hasUnitOfWork = services.Any(d => d.ServiceType == typeof(IWorkflowGovernanceUnitOfWork));
            if (!hasLeaseCaseRepo || !hasUnitOfWork)
            {
                throw new InvalidOperationException(
                    "WorkflowGovernance lease-case persistence is not configured for this environment. "
                    + "In-memory ILeaseCaseRepository / IWorkflowGovernanceUnitOfWork registrations are "
                    + "Development and Testing only (process-local, non-durable). "
                    + "Provide durable EF (or equivalent) persistence before hosting in Production.");
            }

            return services;
        }

        services.TryAddSingleton<ILeaseCaseRepository, InMemoryLeaseCaseRepository>();
        services.TryAddSingleton<IGovernedDocumentRepository, InMemoryGovernedDocumentRepository>();
        services.TryAddSingleton<IDocumentAnalysisRepository, InMemoryDocumentAnalysisRepository>();
        services.TryAddScoped<IWorkflowGovernanceUnitOfWork, InMemoryWorkflowGovernanceUnitOfWork>();

        // Completeness configuration requires explicit providers; never silently invent policy.
        services.TryAddSingleton<IDocumentRequirementProvider, UnconfiguredCompletenessProviders>();
        services.TryAddSingleton<IProposalTemplateProvider, UnconfiguredCompletenessProviders>();
        services.TryAddSingleton<ICorrectionRepository, InMemoryCorrectionRepository>();
        services.TryAddSingleton<ICorrectionSubmissionTransaction, InMemoryCorrectionSubmissionTransaction>();
        services.TryAddSingleton<IDocumentCompletenessAssessmentRepository, InMemoryDocumentCompletenessAssessmentRepository>();

        return services;
    }

    /// <summary>
    /// Registers durable PostgreSQL persistence for WorkflowGovernance using EF Core.
    /// Resolves connection string from parameter, environment variable WORKFLOW_GOVERNANCE_CONNECTION,
    /// or LAND_INTELLIGENCE_CONNECTION.
    /// </summary>
    public static IServiceCollection AddWorkflowGovernancePostgresPersistence(
        this IServiceCollection services,
        string? connectionString = null)
    {
        var resolvedConnection = connectionString
            ?? Environment.GetEnvironmentVariable("WORKFLOW_GOVERNANCE_CONNECTION")
            ?? Environment.GetEnvironmentVariable("LAND_INTELLIGENCE_CONNECTION");

        if (string.IsNullOrWhiteSpace(resolvedConnection))
        {
            throw new InvalidOperationException(
                "Set WORKFLOW_GOVERNANCE_CONNECTION or LAND_INTELLIGENCE_CONNECTION in .env at the repository root.");
        }

        services.AddDbContext<WorkflowGovernanceDbContext>(options =>
        {
            options.UseNpgsql(resolvedConnection, npgsqlOptions =>
            {
                npgsqlOptions.MigrationsHistoryTable("__ef_migrations_history", WorkflowGovernanceDbContext.SchemaName);
            });
        });

        services.AddScoped<WorkflowGovernanceAggregateTracker>();
        services.AddScoped<IWorkflowGovernanceUnitOfWork>(sp =>
            new PostgresWorkflowGovernanceUnitOfWork(
                sp.GetRequiredService<WorkflowGovernanceDbContext>(),
                sp.GetRequiredService<WorkflowGovernanceAggregateTracker>()));
        services.AddScoped<ILeaseCaseRepository>(sp =>
            new PostgresLeaseCaseRepository(
                sp.GetRequiredService<WorkflowGovernanceDbContext>(),
                sp.GetRequiredService<WorkflowGovernanceAggregateTracker>()));
        services.AddScoped<IGovernedDocumentRepository>(sp =>
            new PostgresGovernedDocumentRepository(
                sp.GetRequiredService<WorkflowGovernanceDbContext>(),
                sp.GetRequiredService<WorkflowGovernanceAggregateTracker>()));
        services.AddScoped<IDocumentAnalysisRepository>(sp =>
            new PostgresDocumentAnalysisRepository(
                sp.GetRequiredService<WorkflowGovernanceDbContext>(),
                sp.GetRequiredService<WorkflowGovernanceAggregateTracker>()));
        services.AddScoped<IDocumentCompletenessAssessmentRepository>(sp =>
            new PostgresDocumentCompletenessAssessmentRepository(
                sp.GetRequiredService<WorkflowGovernanceDbContext>(),
                sp.GetRequiredService<WorkflowGovernanceAggregateTracker>()));

        // Durable providers for versioned document requirements and proposal templates
        services.AddScoped<IDocumentRequirementProvider, PostgresDocumentRequirementProvider>();
        services.AddScoped<IProposalTemplateProvider, PostgresProposalTemplateProvider>();
        services.AddScoped<ICorrectionRepository, PostgresCorrectionRepository>();
        services.AddScoped<ICorrectionSubmissionTransaction, PostgresCorrectionSubmissionTransaction>();
        services.AddScoped<ICaseAssignmentStore, PostgresCaseAssignmentStore>();
        services.AddScoped<PostgresCaseParcelLinkStore>();
        services.AddScoped<ICaseParcelLinkStore>(sp => sp.GetRequiredService<PostgresCaseParcelLinkStore>());
        services.AddScoped<ICaseParcelLinkReader>(sp => sp.GetRequiredService<PostgresCaseParcelLinkStore>());
        // Durable store only: the parcel link needs the assignment store, so it is registered with the Postgres persistence.
        services.AddScoped<CaseParcelLinkService>();
        // C3 receiver for the C4 referral handoff. AddGovernanceIntelligenceInfrastructure uses TryAdd for its unconfigured stand-in, so this wins
        // unless C4 turns on its own synthetic PP1 integration (Development plus GovernanceIntelligence:Pp1:EnableSyntheticIntegration).
        services.AddScoped<StateLandGovernance.GovernanceIntelligence.Application.Interfaces.IEarlyGovernanceReferralHandoff, EarlyGovernanceReferralReceiver>();
        services.AddScoped<CaseAssignmentService>();
        services.AddScoped<CompletenessConfigurationWriter>();
        services.AddScoped<IWorkflowPlanningStore, PostgresWorkflowPlanningStore>();
        services.AddScoped<PostgresWorkflowPlanningStore>();
        services.AddScoped<IWorkflowExecutionStore, PostgresWorkflowExecutionStore>();
        services.AddScoped<IWorkflowInboxReader, PostgresWorkflowInboxReader>();
        services.AddScoped<IEvaluationRunStore, PostgresEvaluationRunStore>();

        return services;
    }

    /// <summary>
    /// Registers local filesystem development storage for document content and analysis artifacts.
    /// Implements IDocumentContentWriter, IDocumentContentReader, IAnalysisArtifactWriter, and IAnalysisArtifactReader.
    /// </summary>
    public static IServiceCollection AddWorkflowGovernanceLocalDocumentStorage(
        this IServiceCollection services,
        Microsoft.Extensions.Configuration.IConfiguration? configuration = null,
        Action<Storage.LocalFileStorageOptions>? configureOptions = null)
    {
        services.AddOptions<Storage.LocalFileStorageOptions>();

        if (configuration is not null)
        {
            services.Configure<Storage.LocalFileStorageOptions>(
                configuration.GetSection(Storage.LocalFileStorageOptions.SectionName));
        }

        if (configureOptions is not null)
        {
            services.Configure(configureOptions);
        }

        services.TryAddSingleton<Storage.LocalFileDocumentContentStore>();
        services.TryAddSingleton<IDocumentContentWriter>(sp => sp.GetRequiredService<Storage.LocalFileDocumentContentStore>());
        services.TryAddSingleton<IDocumentContentReader>(sp => sp.GetRequiredService<Storage.LocalFileDocumentContentStore>());

        services.TryAddSingleton<Storage.LocalFileAnalysisArtifactStore>();
        services.TryAddSingleton<Integrations.IAnalysisArtifactWriter>(sp => sp.GetRequiredService<Storage.LocalFileAnalysisArtifactStore>());
        services.TryAddSingleton<IAnalysisArtifactReader>(sp => sp.GetRequiredService<Storage.LocalFileAnalysisArtifactStore>());
        services.AddScoped<IHumanEvidencePageReader, Integrations.HumanEvidencePageReader>();

        return services;
    }

    /// <summary>
    /// Registers the external Document Intelligence HTTP client adapter and typed configuration.
    /// </summary>
    public static IServiceCollection AddWorkflowGovernanceDocumentIntelligence(
        this IServiceCollection services,
        Microsoft.Extensions.Configuration.IConfiguration? configuration = null,
        Action<Integrations.DocumentIntelligenceOptions>? configureOptions = null)
    {
        services.AddOptions<Integrations.DocumentIntelligenceOptions>();

        if (configuration is not null)
        {
            services.Configure<Integrations.DocumentIntelligenceOptions>(
                configuration.GetSection(Integrations.DocumentIntelligenceOptions.SectionName));
            services.Configure<CaseScreeningOptions>(configuration.GetSection("WorkflowGovernance:Screening"));
        }

        if (configureOptions is not null)
        {
            services.Configure(configureOptions);
        }

        services.AddHttpClient<IDocumentIntelligenceService, Integrations.FastApiDocumentIntelligenceService>((sp, client) =>
        {
            var options = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<Integrations.DocumentIntelligenceOptions>>().Value;
            options.Validate();
            client.BaseAddress = new Uri(options.BaseUrl);
            client.Timeout = TimeSpan.FromSeconds(options.RequestTimeoutSeconds);
        });

        services.AddScoped<IDocumentAnalysisExecutionService, Services.DocumentAnalysisExecutionService>();
        services.AddScoped<IHumanEvidencePageReader, Integrations.HumanEvidencePageReader>();
        services.AddHttpClient<IProposalTemplateMappingService, Integrations.ProposalTemplateMappingService>((sp, client) =>
        {
            var options = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<Integrations.DocumentIntelligenceOptions>>().Value;
            client.BaseAddress = new Uri(options.BaseUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(options.RequestTimeoutSeconds);
        });

        return services;
    }

    /// <summary>
    /// Overload for configuring Document Intelligence options via action delegate.
    /// </summary>
    public static IServiceCollection AddWorkflowGovernanceDocumentIntelligence(
        this IServiceCollection services,
        Action<Integrations.DocumentIntelligenceOptions> configureOptions)
        => services.AddWorkflowGovernanceDocumentIntelligence(configuration: null, configureOptions: configureOptions);

    /// <summary>Walks up from the app and working folders to find a repo-relative config file.</summary>
    internal static string? FindUp(string relative)
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
                foreach (var candidate in new[] { Path.Combine(dir.FullName, relative), Path.Combine(dir.FullName, "StateLandGovernance", relative) })
                    if (File.Exists(candidate)) return candidate;
        return null;
    }
}
