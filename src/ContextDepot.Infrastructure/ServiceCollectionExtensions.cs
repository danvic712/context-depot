using ContextDepot.Application.ActivityRecords.Contracts;
using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.AgentSessions.Contracts;
using ContextDepot.Application.Bootstrap.Contracts;
using ContextDepot.Application.Contexts.Contracts;
using ContextDepot.Application.Documents.Contracts;
using ContextDepot.Application.Embeddings;
using ContextDepot.Application.IndexRepair.Contracts;
using ContextDepot.Application.SemanticRetrieval.Contracts;
using ContextDepot.Application.Settings.Contracts;
using ContextDepot.Application.Setup.Contracts;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Application.Shared.Runtime.Contracts;
using ContextDepot.Application.Telemetry.Contracts;
using ContextDepot.Application.VectorIndex.Contracts;
using ContextDepot.Application.Workspaces.Contracts;
using ContextDepot.Infrastructure.AgentSessions;
using ContextDepot.Infrastructure.Contracts;
using ContextDepot.Infrastructure.Access;
using ContextDepot.Infrastructure.Exceptions;
using ContextDepot.Infrastructure.HealthChecks;
using ContextDepot.Infrastructure.Jobs;
using ContextDepot.Infrastructure.Markdown;
using ContextDepot.Infrastructure.Options;
using ContextDepot.Infrastructure.Repositories;
using ContextDepot.Infrastructure.RuntimeConfiguration;
using ContextDepot.Infrastructure.Telemetry;
using ContextDepot.Infrastructure.VectorStore;
using Hangfire;
using Hangfire.InMemory;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using Pgvector;

namespace ContextDepot.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddContextDepotBackgroundJobs(this IServiceCollection services)
    {
        services.AddHangfire((_, configuration) => configuration
            .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
            .UseSimpleAssemblyNameTypeSerializer()
            .UseRecommendedSerializerSettings()
            .UseInMemoryStorage(new InMemoryStorageOptions
            {
                MaxExpirationTime = TimeSpan.FromHours(1),
                MaxStateHistoryLength = 10
            }));
        services.AddSingleton<SessionCaptureJob>();
        services.AddSingleton<KnowledgeReviewJob>();
        services.AddSingleton<IndexRepairJob>();
        services.AddSingleton<ApplicationSettingsRefreshJob>();
        services.AddSingleton<InferenceRuntimeRefreshJob>();
        services.AddSingleton<BackgroundJobRegistrar>();
        return services;
    }

    public static IServiceCollection AddContextDepotInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("ContextDepot");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new ContextDepotApplicationException(ApplicationErrorCodes.DatabaseUnavailable);
        }

        if (configuration is not IConfigurationBuilder configurationBuilder)
        {
            throw new InvalidOperationException(InfrastructureErrorCodes.ApplicationSettingsBuilderRequired);
        }

        var settingsConfigurationSource = new DatabaseApplicationSettingsConfigurationSource();
        configurationBuilder.Add(settingsConfigurationSource);
        var settingsConfigurationProvider = settingsConfigurationSource.Provider
            ?? throw new InvalidOperationException(InfrastructureErrorCodes.ApplicationSettingsProviderNotInitialized);
        services.AddSingleton(settingsConfigurationProvider);
        services.PostConfigure<SessionCaptureOptions>(settingsConfigurationProvider.ConfigureSessionCapture);
        services.AddSingleton<DatabaseApplicationSettingsSnapshotBuilder>();
        services.AddSingleton<DatabaseApplicationSettingsSnapshotLoader>();
        services.AddSingleton<TelemetryRuntimeState>();
        services.AddScoped<ITelemetrySettingsRepository, TelemetrySettingsRepository>();
        services.AddSingleton<ITelemetrySettingsPublisher>(sp => sp.GetRequiredService<DatabaseApplicationSettingsSnapshotLoader>());
        services.AddSingleton<IAgentSessionSettingsPublisher>(sp => sp.GetRequiredService<DatabaseApplicationSettingsSnapshotLoader>());
        services.AddSingleton<IActivityCollectionSettingsPublisher>(sp => sp.GetRequiredService<DatabaseApplicationSettingsSnapshotLoader>());
        services.AddSingleton<InferenceRuntimeSnapshotAccessor>();
        services.AddScoped(sp => new ScopedInferenceRuntimeSnapshot(
            sp.GetRequiredService<InferenceRuntimeSnapshotAccessor>().Current));
        services.AddSingleton<InferenceRuntimeSnapshotLoader>();
        services.AddSingleton<InferenceRuntimeSnapshotRefresher>();
        services.AddScoped<IConfigureOptions<EmbeddingOptions>, ConfigureEmbeddingOptionsFromInferenceSnapshot>();
        services.AddSingleton<ContextDepotStartupInitializer>();
        services.AddSingleton<IndexRepairCycleRunner>();
        services.AddSingleton<SessionCaptureCycleRunner>();
        services.AddSingleton<CaptureWakeup>();
        services.AddSingleton<ICaptureWakeup>(sp => sp.GetRequiredService<CaptureWakeup>());
        services.AddHostedService(sp => sp.GetRequiredService<CaptureWakeup>());
        services.AddSingleton<ISessionContentProtector,
            SessionContentProtector>();
        services.AddScoped<ISessionRepository, SessionRepository>();
        services.AddScoped<ISessionCaptureRepository, SessionCaptureRepository>();
        services.Configure<Dictionary<string, CaptureHostRegistration>>(configuration.GetSection("CaptureHosts"));
        services.AddScoped<ISessionCaptureInboxRepository, SessionCaptureInboxRepository>();
        services.AddScoped<ISessionCaptureStatusRepository, SessionCaptureStatusRepository>();
        services.AddScoped<SessionCapturePlanRepository>();
        services.AddScoped<ISessionCapturePlanRepository>(sp => sp.GetRequiredService<SessionCapturePlanRepository>());
        services.AddScoped<ICaptureBatch, CaptureBatch>();
        services.AddScoped<CaptureVerification>();
        services.AddScoped<CaptureRecall>();
        services.AddSingleton<ICaptureEvidenceProtector, CaptureEvidenceProtector>();
        services.AddScoped<ISessionCaptureCallBudget, SessionCaptureCallBudget>();
        services.AddScoped<ISessionRoutingCandidateRepository, SessionRoutingCandidateRepository>();
        services.AddScoped<ISessionWorkspaceRouter, AgentFrameworkWorkspaceRouter>();
        services.AddScoped<SessionWorkspacePreparation>();
        services.AddScoped<ISessionCaptureAuthorization,
            SessionCaptureAuthorization>();
        services.AddScoped<IMemoryExtractionService,
            AgentFrameworkMemoryExtractor>();
        services.AddScoped<IChatClient>(sp =>
        {
            var chat = sp.GetRequiredService<ScopedInferenceRuntimeSnapshot>().Value.Chat;
            if (chat is null)
            {
                throw new InvalidOperationException(InfrastructureErrorCodes.SessionMemoryChatUnavailable);
            }
            var client = new OpenAI.OpenAIClient(new System.ClientModel.ApiKeyCredential(chat.ApiKey),
                new OpenAI.OpenAIClientOptions
                {
                    Endpoint = chat.Endpoint,
                    NetworkTimeout = TimeSpan.FromSeconds(chat.TimeoutSeconds),
                    RetryPolicy = new System.ClientModel.Primitives.ClientRetryPolicy(0)
                });
            return client.GetChatClient(chat.ModelName).AsIChatClient();
        });

        services.AddDbContext<ContextDepotDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("ef_migrations", "public")));
        services.AddMemoryCache();
        services.AddOptions<VectorCoverageOptions>()
            .Bind(configuration.GetSection("ContextDepot:VectorCoverage"))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<VectorCoverageOptions>, VectorCoverageOptionsValidator>();
        services.AddOptions<PostgreSqlVectorStoreOptions>()
            .Bind(configuration.GetSection("ContextDepot:VectorStore"))
            .Validate(options => !string.IsNullOrWhiteSpace(options.Schema), InfrastructureErrorCodes.VectorStoreSchemaRequired)
            .ValidateOnStart();
        services.AddSingleton<NpgsqlDataSource>(_ =>
        {
            var dataSourceBuilder = new NpgsqlDataSourceBuilder(connectionString);
            dataSourceBuilder.UseVector();
            return dataSourceBuilder.Build();
        });
        services.AddSingleton<PostgreSqlVectorStore>();
        services.AddSingleton<VectorCollectionInitializer>();
        services.AddScoped<VectorCoverageSnapshotProvider>();
        services.AddSingleton<VectorCoverageComputationGate>();
        services.AddScoped<IAgentSessionSettingsRepository, AgentSessionSettingsRepository>();
        services.AddScoped<IActivityCollectionSettingsRepository, ActivityCollectionSettingsRepository>();
        services.AddSingleton<ContextDepot.Infrastructure.ActivityRecords.CaptureLinks>();
        services.AddScoped<ICaptureActivityRepository, CaptureActivityRepository>();
        services.AddHostedService<CaptureActivityWorker>();
        services.AddScoped<IActivityRecordRepository, ActivityRecordRepository>();
        services.AddScoped<IActivityQueryRepository, ActivityQueryRepository>();
        services.AddScoped<IAppearanceSettingsRepository, AppearanceSettingsRepository>();
        services.AddScoped<ISetupRepository, SetupRepository>();
        services.AddScoped<IAccessKeyRepository, AccessKeyRepository>();
        services.AddScoped<ISettingsOverviewRepository, SettingsOverviewRepository>();
        services.AddScoped<IInferenceSettingsRepository, InferenceSettingsRepository>();
        services.AddScoped<ContextDepot.Application.Overview.IOverviewRepository, OverviewRepository>();
        services.AddScoped<IWorkspaceRepository, WorkspaceRepository>();
        services.AddScoped<IWorkspaceBrowserRepository, WorkspaceBrowserRepository>();
        services.AddScoped<IContextRepository, ContextRepository>();
        services.AddScoped<IContextQueryRepository, ContextQueryRepository>();
        services.AddScoped<IDocumentRepository, DocumentRepository>();
        services.AddScoped<IDocumentManagementRepository, DocumentManagementRepository>();
        services.AddScoped<Application.Reviews.Contracts.IReviewRepository, ReviewRepository>();
        services.AddSingleton<ReviewFingerprintKey>();
        services.AddSingleton<ReviewEvidenceSettings>();
        services.AddScoped<ReviewCapture>();
        services.AddScoped<IContextManagementRepository, ContextManagementRepository>();
        services.AddScoped<IKnowledgeMoveRepository, KnowledgeMoveRepository>();
        services.AddScoped<IIndexRepairRepository, PostgreSqlIndexRepairRepository>();
        services.AddScoped<ISemanticRetrievalRepository, VectorDataSemanticRetrievalRepository>();
        services.AddScoped<IBootstrapRepository, BootstrapRepository>();
        services.AddScoped<IVectorIndexRepository, VectorDataVectorIndexRepository>();
        services.AddHealthChecks()
            .AddCheck<PostgreSqlHealthCheck>("postgresql")
            .AddCheck<VectorCoverageHealthCheck>("vector_coverage");

        services.AddScoped<WorkspaceAccessContext>();
        services.AddScoped<VisibleWorkspaceTopologyProvider>();
        services.AddScoped<IWorkspaceAccessContext>(sp => sp.GetRequiredService<WorkspaceAccessContext>());
        services.AddSingleton<AccessKeySecretHasher>();
        services.AddSingleton<IAccessKeySecretGenerator>(sp => sp.GetRequiredService<AccessKeySecretHasher>());
        services.AddScoped<IAccessKeyAuthenticator, AccessKeyAuthenticator>();
        services.AddSingleton<IIdGenerator, GuidV7IdGenerator>();

        services.AddOptions<MarkdownStoreOptions>()
            .Bind(configuration.GetSection("ContextDepot"))
            .Validate(options => !string.IsNullOrWhiteSpace(options.Root), ApplicationErrorCodes.MarkdownRootUnavailable)
            .ValidateOnStart();
        services.AddSingleton<FileSystemMarkdownStore>();
        services.AddSingleton<IMarkdownStore>(sp => sp.GetRequiredService<FileSystemMarkdownStore>());
        services.AddHealthChecks().AddCheck<MarkdownStoreHealthCheck>("markdown_root");

        return services;
    }
}
