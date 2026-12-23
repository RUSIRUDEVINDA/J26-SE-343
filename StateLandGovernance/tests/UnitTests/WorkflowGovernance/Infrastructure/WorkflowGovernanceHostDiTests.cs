using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StateLandGovernance.BuildingBlocks.CQRS;
using StateLandGovernance.BuildingBlocks.DependencyInjection;
using StateLandGovernance.GovernanceIntelligence.Application.Commands;
using StateLandGovernance.GovernanceIntelligence.Application.Interfaces;
using StateLandGovernance.GovernanceIntelligence.Domain.Services;
using StateLandGovernance.GovernanceIntelligence.Infrastructure.DependencyInjection;
using StateLandGovernance.GovernanceIntelligence.Infrastructure.Persistence;
using StateLandGovernance.WorkflowGovernance.Application;
using StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;
using StateLandGovernance.WorkflowGovernance.Application.Interfaces;
using StateLandGovernance.WorkflowGovernance.Application.Queries;
using StateLandGovernance.WorkflowGovernance.Infrastructure;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Integrations;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Persistence;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Repositories;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Services;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Storage;
using StateLandGovernance.WorkflowGovernance.Presentation;
using Xunit;

namespace StateLandGovernance.UnitTests.WorkflowGovernance.Infrastructure;

public sealed class WorkflowGovernanceHostDiTests
{
    [Fact]
    public void AddWorkflowGovernance_ApplicationAndInfrastructure_ResolvesLeaseCaseHandlers()
    {
        var services = new ServiceCollection();
        services.AddWorkflowGovernanceApplication();
        services.AddWorkflowGovernanceInfrastructure(allowInMemoryLeasePersistence: true);

        // Stubs for Batch 4A.2–4A.5 downstream ports deferred to Batch 4B infrastructure
        services.AddScoped<IGovernedDocumentRepository>(_ => null!);
        services.AddScoped<IDocumentAnalysisRepository>(_ => null!);
        services.AddScoped<IDocumentCompletenessAssessmentRepository>(_ => null!);
        services.AddScoped<IProposalTemplateProvider>(_ => null!);
        services.AddScoped<IDocumentRequirementProvider>(_ => null!);
        services.AddScoped<IComponent4ScreeningGateway>(_ => null!);

        using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions
            {
                ValidateScopes = true,
                ValidateOnBuild = true
            });

        using var scope = provider.CreateScope();
        var sp = scope.ServiceProvider;

        Assert.NotNull(sp.GetRequiredService<ILeaseCaseRepository>());
        Assert.NotNull(sp.GetRequiredService<IWorkflowGovernanceUnitOfWork>());
        Assert.NotNull(sp.GetRequiredService<TimeProvider>());
        Assert.NotNull(sp.GetRequiredService<ICommandHandler<RegisterLeaseCaseCommand, LeaseCaseDto>>());
        Assert.NotNull(sp.GetRequiredService<RegisterLeaseCaseCommandHandler>());
        Assert.NotNull(sp.GetRequiredService<IQueryHandler<GetLeaseCaseByIdQuery, LeaseCaseDto>>());
        Assert.NotNull(sp.GetRequiredService<GetLeaseCaseByIdQueryHandler>());
    }

    [Fact]
    public void AddWorkflowGovernanceInfrastructure_rejects_in_memory_when_not_allowed()
    {
        var services = new ServiceCollection();
        services.AddWorkflowGovernanceApplication();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            services.AddWorkflowGovernanceInfrastructure(allowInMemoryLeasePersistence: false));

        Assert.Contains("Development and Testing only", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NormalProductionComposition_WithDemoDisabled_BuildsSuccessfullyWithoutDemoGraph()
    {
        var services = new ServiceCollection();

        // 1. Simulate Production environment and configuration with demo disabled
        var environment = new StubHostEnvironment { EnvironmentName = "Production" };
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["WorkflowGovernance:OcrDemo:Enabled"] = "false"
            })
            .Build();

        var isOcrDemoEnabled = environment.IsDevelopment()
            && configuration.GetValue<bool>("WorkflowGovernance:OcrDemo:Enabled", false);

        // 2. Supply durable repository placeholders that production provides (Batch 4B)
        services.AddScoped<ICorrectionRepository>(_ => null!);
        services.AddScoped<ICorrectionSubmissionTransaction>(_ => null!);
        services.AddScoped<ILeaseCaseRepository>(_ => null!);
        services.AddScoped<IWorkflowGovernanceUnitOfWork>(_ => null!);
        services.AddScoped<IGovernedDocumentRepository>(_ => null!);
        services.AddScoped<IDocumentAnalysisRepository>(_ => null!);
        services.AddScoped<IDocumentCompletenessAssessmentRepository>(_ => null!);
        services.AddScoped<IProposalTemplateProvider>(_ => null!);
        services.AddScoped<IDocumentRequirementProvider>(_ => null!);
        services.AddScoped<IComponent4ScreeningGateway>(_ => null!);

        // 3. Register production modules
        services.AddLogging();
        services.AddWorkflowGovernanceApplication();
        services.AddWorkflowGovernanceInfrastructure(environment);
        services.AddWorkflowGovernancePresentation(configuration);

        // When demo is disabled, demo storage and document intelligence must NOT be registered
        if (isOcrDemoEnabled)
        {
            services.AddWorkflowGovernanceLocalDocumentStorage(configuration);
            services.AddWorkflowGovernanceDocumentIntelligence(configuration);
        }

        // 4. Build with strict validation
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });

        // 5. Assert: No in-memory demo repositories
        Assert.Null(services.FirstOrDefault(d => d.ImplementationType == typeof(InMemoryGovernedDocumentRepository)));
        Assert.Null(services.FirstOrDefault(d => d.ImplementationType == typeof(InMemoryDocumentAnalysisRepository)));

        // 6. Assert: No local document store
        Assert.Null(provider.GetService<IDocumentContentReader>());
        Assert.Null(provider.GetService<IDocumentContentWriter>());

        // 7. Assert: No local artifact store
        Assert.Null(provider.GetService<IAnalysisArtifactWriter>());
        Assert.Null(provider.GetService<IAnalysisArtifactReader>());

        // 8. Assert: No temporary OCR execution service requiring missing demo storage
        Assert.Null(provider.GetService<IDocumentAnalysisExecutionService>());
        Assert.Null(provider.GetService<IDocumentIntelligenceService>());
    }

    [Fact]
    public void DevelopmentDemoComposition_WithDemoEnabled_ResolvesCompleteDemoGraph()
    {
        var services = new ServiceCollection();

        // 1. Simulate Development environment and configuration with demo enabled
        var environment = new StubHostEnvironment { EnvironmentName = "Development" };
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["WorkflowGovernance:OcrDemo:Enabled"] = "true",
                ["WorkflowGovernance:DocumentIntelligence:BaseUrl"] = "http://127.0.0.1:8009",
                ["WorkflowGovernance:LocalStorage:RootPath"] = ".test-data/workflow-governance"
            })
            .Build();

        var isOcrDemoEnabled = environment.IsDevelopment()
            && configuration.GetValue<bool>("WorkflowGovernance:OcrDemo:Enabled", false);

        // 2. Register development demo modules
        services.AddLogging();
        services.AddWorkflowGovernanceApplication();
        services.AddWorkflowGovernanceInfrastructure(environment);
        services.AddWorkflowGovernancePresentation(configuration);

        if (isOcrDemoEnabled)
        {
            services.AddWorkflowGovernanceLocalDocumentStorage(configuration);
            services.AddWorkflowGovernanceDocumentIntelligence(configuration);
        }

        // 3. Build with strict validation
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });

        using var scope = provider.CreateScope();
        var sp = scope.ServiceProvider;

        // 4. Assert complete demo graph resolves to exact expected types
        var docRepo = sp.GetRequiredService<IGovernedDocumentRepository>();
        Assert.IsType<InMemoryGovernedDocumentRepository>(docRepo);

        var analysisRepo = sp.GetRequiredService<IDocumentAnalysisRepository>();
        Assert.IsType<InMemoryDocumentAnalysisRepository>(analysisRepo);

        var contentReader = sp.GetRequiredService<IDocumentContentReader>();
        Assert.IsType<LocalFileDocumentContentStore>(contentReader);

        var contentWriter = sp.GetRequiredService<IDocumentContentWriter>();
        Assert.IsType<LocalFileDocumentContentStore>(contentWriter);

        var artifactWriter = sp.GetRequiredService<IAnalysisArtifactWriter>();
        Assert.IsType<LocalFileAnalysisArtifactStore>(artifactWriter);

        var artifactReader = sp.GetRequiredService<IAnalysisArtifactReader>();
        Assert.IsType<LocalFileAnalysisArtifactStore>(artifactReader);

        var intelligenceService = sp.GetRequiredService<IDocumentIntelligenceService>();
        Assert.IsType<FastApiDocumentIntelligenceService>(intelligenceService);

        var executionService = sp.GetRequiredService<IDocumentAnalysisExecutionService>();
        Assert.IsType<DocumentAnalysisExecutionService>(executionService);
    }

    [Fact]
    public void DevelopmentDemoComposition_WithDevelopmentConfiguration_Binds600SecondsTimeout()
    {
        var services = new ServiceCollection();

        var environment = new StubHostEnvironment { EnvironmentName = "Development" };
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["WorkflowGovernance:OcrDemo:Enabled"] = "true",
                ["WorkflowGovernance:DocumentIntelligence:BaseUrl"] = "http://127.0.0.1:8009",
                ["WorkflowGovernance:DocumentIntelligence:RequestTimeoutSeconds"] = "600",
                ["WorkflowGovernance:LocalStorage:RootPath"] = ".test-data/workflow-governance"
            })
            .Build();

        services.AddLogging();
        services.AddWorkflowGovernanceApplication();
        services.AddWorkflowGovernanceInfrastructure(environment);
        services.AddWorkflowGovernancePresentation(configuration);
        services.AddWorkflowGovernanceLocalDocumentStorage(configuration);
        services.AddWorkflowGovernanceDocumentIntelligence(configuration);

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });

        using var scope = provider.CreateScope();
        var intelligenceService = scope.ServiceProvider.GetRequiredService<IDocumentIntelligenceService>();
        var typedService = Assert.IsType<FastApiDocumentIntelligenceService>(intelligenceService);

        Assert.Equal(TimeSpan.FromSeconds(600), typedService.ConfiguredHttpClientTimeout);
    }

    [Fact]
    public void PreExistingRepositories_AreNotOverriddenByInfrastructureRegistration()
    {
        var services = new ServiceCollection();

        // Register custom/durable repository implementations before Infrastructure
        var customDocRepo = new CustomTestGovernedDocumentRepository();
        var customAnalysisRepo = new CustomTestDocumentAnalysisRepository();
        services.AddSingleton<IGovernedDocumentRepository>(customDocRepo);
        services.AddSingleton<IDocumentAnalysisRepository>(customAnalysisRepo);

        services.AddWorkflowGovernanceApplication();
        services.AddWorkflowGovernanceInfrastructure(allowInMemoryLeasePersistence: true);

        using var provider = services.BuildServiceProvider();

        var resolvedDocRepo = provider.GetRequiredService<IGovernedDocumentRepository>();
        var resolvedAnalysisRepo = provider.GetRequiredService<IDocumentAnalysisRepository>();

        // Custom registrations MUST NOT be overwritten by TryAdd
        Assert.Same(customDocRepo, resolvedDocRepo);
        Assert.Same(customAnalysisRepo, resolvedAnalysisRepo);
    }

    [Fact]
    public void PostgresPersistenceRegistration_ResolvesDurableRepositoriesAndUnitOfWork()
    {
        var services = new ServiceCollection();
        var dummyConn = "Host=localhost;Database=test_db;Username=test;Password=test";

        services.AddWorkflowGovernanceApplication();
        services.AddWorkflowGovernancePostgresPersistence(dummyConn);
        services.AddWorkflowGovernanceInfrastructure(allowInMemoryLeasePersistence: true);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var sp = scope.ServiceProvider;

        var uow = sp.GetRequiredService<IWorkflowGovernanceUnitOfWork>();
        var caseRepo = sp.GetRequiredService<ILeaseCaseRepository>();
        var docRepo = sp.GetRequiredService<IGovernedDocumentRepository>();
        var analysisRepo = sp.GetRequiredService<IDocumentAnalysisRepository>();
        var assessmentRepo = sp.GetRequiredService<IDocumentCompletenessAssessmentRepository>();

        Assert.IsType<PostgresWorkflowGovernanceUnitOfWork>(uow);
        Assert.IsType<PostgresLeaseCaseRepository>(caseRepo);
        Assert.IsType<PostgresGovernedDocumentRepository>(docRepo);
        Assert.IsType<PostgresDocumentAnalysisRepository>(analysisRepo);
        Assert.IsType<PostgresDocumentCompletenessAssessmentRepository>(assessmentRepo);
    }

    [Fact]
    public void HostComposition_WithComponent4Present_ResolvesComponent4ScreeningGatewayWithoutConstructorAmbiguity()
    {
        var services = new ServiceCollection();
        var environment = new StubHostEnvironment { EnvironmentName = "Development" };
        var configuration = new ConfigurationBuilder().Build();

        services.AddLogging();
        services.AddBuildingBlocks();
        services.AddWorkflowGovernanceApplication();
        services.AddWorkflowGovernanceInfrastructure(environment);

        // Component 4 services as configured in Api/Program.cs
        services.AddSingleton<IRegulatoryComplianceEngine, RegulatoryComplianceEngine>();
        services.AddSingleton<IRegulatoryRuleProvider, InMemoryRegulatoryRuleProvider>();
        services.AddGovernanceIntelligenceInfrastructure(configuration, environment);
        AddHostPresentationHandlers(services);
        services.AddSingleton<IGovernanceAuditCaseHistoryReader, StubAuditCaseHistoryReader>();
        services.AddTransient<EvaluateComplianceCommandHandler>();

        // Build with strict validation (ValidateScopes = true, ValidateOnBuild = true) exactly like Api in Development
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });

        using var scope = provider.CreateScope();
        var gateway = scope.ServiceProvider.GetRequiredService<IComponent4ScreeningGateway>();

        Assert.NotNull(gateway);
        Assert.IsType<Component4ScreeningGateway>(gateway);
    }

    [Fact]
    public void HostComposition_InDevelopmentWithPostgresPersistence_ResolvesAuditHistoryHandlerAndReader()
    {
        var services = new ServiceCollection();
        var environment = new StubHostEnvironment { EnvironmentName = "Development" };
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:GovernanceIntelligenceConnection"] =
                    "Host=localhost;Port=5432;Database=state_land_governance;Username=postgres;Password=postgres"
            })
            .Build();

        services.AddLogging();
        services.AddBuildingBlocks();
        services.AddWorkflowGovernanceApplication();
        services.AddWorkflowGovernanceInfrastructure(environment);

        services.AddSingleton<IRegulatoryComplianceEngine, RegulatoryComplianceEngine>();
        services.AddSingleton<IRegulatoryRuleProvider, InMemoryRegulatoryRuleProvider>();
        services.AddGovernanceIntelligenceInfrastructure(configuration, environment);
        AddHostPresentationHandlers(services);

        // Build with strict validation (ValidateScopes = true, ValidateOnBuild = true) exactly like Api in Development
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });

        using var scope = provider.CreateScope();
        var handler = scope.ServiceProvider.GetRequiredService<StateLandGovernance.GovernanceIntelligence.Application.Queries.GetAuditHistoryByCaseQueryHandler>();
        var reader = scope.ServiceProvider.GetRequiredService<StateLandGovernance.GovernanceIntelligence.Application.Interfaces.IGovernanceAuditCaseHistoryReader>();

        Assert.NotNull(handler);
        Assert.NotNull(reader);
        Assert.IsType<StateLandGovernance.GovernanceIntelligence.Infrastructure.Repositories.PostgresGovernanceAuditRepository>(reader);
    }

    /// <summary>
    /// What AddEarlyGovernanceScreening and AddGovernanceConflictDetection add in the real host. The host may also
    /// pick up a repository .env (EnvFileLoader), which switches the module to Postgres mode, so both composition
    /// tests register these to stay valid whichever mode the process ends up in.
    /// </summary>
    private static void AddHostPresentationHandlers(IServiceCollection services)
    {
        services.AddSingleton<StateLandGovernance.GovernanceIntelligence.Domain.Services.IEarlyGovernanceScreeningEngine, StateLandGovernance.GovernanceIntelligence.Domain.Services.EarlyGovernanceScreeningEngine>();
        services.AddTransient<StateLandGovernance.GovernanceIntelligence.Application.Commands.ScreenEarlyGovernanceCommandHandler>();
        services.AddSingleton<StateLandGovernance.GovernanceIntelligence.Application.Interfaces.IEarlyGovernanceReferralPolicy, StateLandGovernance.GovernanceIntelligence.Application.Interfaces.UnconfiguredEarlyGovernanceReferralPolicy>();
        services.AddSingleton<StateLandGovernance.GovernanceIntelligence.Domain.Services.IGovernanceConflictEngine, StateLandGovernance.GovernanceIntelligence.Domain.Services.GovernanceConflictEngine>();
        services.AddTransient<StateLandGovernance.GovernanceIntelligence.Application.Commands.DetectConflictsCommandHandler>();
    }

    private sealed class CustomTestGovernedDocumentRepository : IGovernedDocumentRepository
    {
        public Task<StateLandGovernance.WorkflowGovernance.Domain.Documents.GovernedDocument?> GetByIdAsync(
            StateLandGovernance.WorkflowGovernance.Domain.Documents.GovernedDocumentId id,
            CancellationToken cancellationToken = default) => Task.FromResult<StateLandGovernance.WorkflowGovernance.Domain.Documents.GovernedDocument?>(null);

        public Task<IReadOnlyList<StateLandGovernance.WorkflowGovernance.Domain.Documents.GovernedDocument>> GetByLeaseCaseIdAsync(
            StateLandGovernance.WorkflowGovernance.Domain.LeaseCases.LeaseCaseId leaseCaseId,
            CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<StateLandGovernance.WorkflowGovernance.Domain.Documents.GovernedDocument>>(Array.Empty<StateLandGovernance.WorkflowGovernance.Domain.Documents.GovernedDocument>());

        public Task AddAsync(
            StateLandGovernance.WorkflowGovernance.Domain.Documents.GovernedDocument document,
            CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class CustomTestDocumentAnalysisRepository : IDocumentAnalysisRepository
    {
        public Task<StateLandGovernance.WorkflowGovernance.Domain.DocumentAnalysis.DocumentAnalysis?> GetByIdAsync(
            StateLandGovernance.WorkflowGovernance.Domain.DocumentAnalysis.DocumentAnalysisId id,
            CancellationToken cancellationToken = default) => Task.FromResult<StateLandGovernance.WorkflowGovernance.Domain.DocumentAnalysis.DocumentAnalysis?>(null);

        public Task<StateLandGovernance.WorkflowGovernance.Domain.DocumentAnalysis.DocumentAnalysis?> GetByDocumentVersionIdAsync(
            StateLandGovernance.WorkflowGovernance.Domain.Documents.DocumentVersionId documentVersionId,
            CancellationToken cancellationToken = default) => Task.FromResult<StateLandGovernance.WorkflowGovernance.Domain.DocumentAnalysis.DocumentAnalysis?>(null);

        public Task AddAsync(
            StateLandGovernance.WorkflowGovernance.Domain.DocumentAnalysis.DocumentAnalysis documentAnalysis,
            CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class StubHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "StateLandGovernance.Api";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    private sealed class StubAuditCaseHistoryReader : StateLandGovernance.GovernanceIntelligence.Application.Interfaces.IGovernanceAuditCaseHistoryReader
    {
        public Task<string?> GetCaseIdByAuditRecordIdAsync(
            Guid auditRecordId, CancellationToken cancellationToken = default) =>
            Task.FromResult<string?>(null);

        public Task<IReadOnlyList<StateLandGovernance.GovernanceIntelligence.Application.DTOs.GovernanceAuditCaseHistoryDto>> GetByCaseIdAsync(
            string caseId, int limit, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<StateLandGovernance.GovernanceIntelligence.Application.DTOs.GovernanceAuditCaseHistoryDto>>(
                Array.Empty<StateLandGovernance.GovernanceIntelligence.Application.DTOs.GovernanceAuditCaseHistoryDto>());
    }
}
