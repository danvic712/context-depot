using ContextDepot.Application.ActivityRecords;
using ContextDepot.Application.ActivityRecords.Contracts;
using ContextDepot.Application.AgentContext.Contracts;
using ContextDepot.Application.AgentContext;
using ContextDepot.Application.AgentSessions.Contracts;
using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.Bootstrap.Contracts;
using ContextDepot.Application.Bootstrap;
using ContextDepot.Application.Contexts.Contracts;
using ContextDepot.Application.Contexts;
using ContextDepot.Application.Documents.Contracts;
using ContextDepot.Application.Documents;
using ContextDepot.Application.Embeddings;
using ContextDepot.Application.IndexRepair.Contracts;
using ContextDepot.Application.IndexRepair;
using ContextDepot.Application.Retrieval;
using ContextDepot.Application.SemanticRetrieval;
using ContextDepot.Application.Settings.Contracts;
using ContextDepot.Application.Settings.Dtos;
using ContextDepot.Application.Settings.Validators;
using ContextDepot.Application.Settings;
using ContextDepot.Application.Setup.Contracts;
using ContextDepot.Application.Setup;
using ContextDepot.Application.Shared.Runtime.Contracts;
using ContextDepot.Application.Shared.Safety.Contracts;
using ContextDepot.Application.Shared.Safety;
using ContextDepot.Application.Telemetry;
using ContextDepot.Application.Telemetry.Contracts;
using ContextDepot.Application.Workspaces.Contracts;
using ContextDepot.Application.Workspaces;
using FluentValidation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ContextDepot.Application;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddContextDepotApplication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddSingleton(TimeProvider.System);
        var sessionSection = configuration.GetSection("AgentSessions");
        services.AddSingleton<IOptionsChangeTokenSource<SessionCaptureOptions>>(
            new ConfigurationChangeTokenSource<SessionCaptureOptions>(sessionSection));
        services.AddOptions<SessionCaptureOptions>()
            .Configure(options => options.BindLegacySettings(sessionSection))
            .Validate(o => o.MaxAttempts is >= 1 and <= 5 &&
                o.RetentionHours is >= 1 and <= 168 && o.MaxCallsPerHour is >= 1 and <= 300 &&
                o.MaxPendingEventsPerKey is >= 2 and <= 10000 && o.ExtractionTimeoutSeconds is >= 1 and <= 120,
                ContextDepot.Application.Shared.Exceptions.ApplicationErrorCodes.InvalidSessionCapture).ValidateOnStart();
        services.AddScoped<ISessionAppService, SessionAppService>();
        services.AddScoped<ISessionCaptureStatusAppService, SessionCaptureStatusAppService>();
        services.AddScoped<ISessionCaptureAppService,
            SessionCaptureAppService>();
        services.AddScoped<MemoryCaptureProcessor>();
        services.AddScoped<ISetupAppService, SetupAppService>();
        services.AddSingleton<DocumentWriteCoordinator>();
        services.AddSingleton<HeadingAwareMarkdownChunker>();
        services.AddOptions<EmbeddingOptions>();
        services.AddSingleton<IValidateOptions<EmbeddingOptions>, EmbeddingOptionsValidator>();
        services.AddOptions<RetrievalOptions>()
            .Bind(configuration.GetSection("ContextDepot:Retrieval"), binder => binder.ErrorOnUnknownConfiguration = true)
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<RetrievalOptions>, RetrievalOptionsValidator>();
        var indexRepairSection = configuration.GetSection("ContextDepot:IndexRepair");
        services.AddOptions<IndexRepairOptions>()
            .Configure(options =>
            {
                var values = indexRepairSection.GetChildren()
                    .Where(section => !section.Key.Equals("PollIntervalSeconds", StringComparison.OrdinalIgnoreCase))
                    .SelectMany(section => section.AsEnumerable())
                    .Select(value => new KeyValuePair<string, string?>(
                        value.Key[(indexRepairSection.Path.Length + 1)..], value.Value));
                var filteredConfiguration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
                using var configurationLifetime = (IDisposable)filteredConfiguration;
                filteredConfiguration.Bind(options, binder => binder.ErrorOnUnknownConfiguration = true);
            })
            .ValidateOnStart();
        services.AddSingleton<IOptionsChangeTokenSource<IndexRepairOptions>>(
            new ConfigurationChangeTokenSource<IndexRepairOptions>(indexRepairSection));
        services.AddSingleton<IValidateOptions<IndexRepairOptions>, IndexRepairOptionsValidator>();
        services.AddScoped<AgentSessionSettingsAppService>();
        services.AddScoped<IActivityCollectionSettingsService, ActivityCollectionSettingsAppService>();
        var deployment = configuration.GetSection("ContextDepot:Telemetry");
        services.AddSingleton(new TelemetryDestinationPolicy(deployment["CredentialHeader"]));
        services.AddScoped<ITelemetrySettingsService, TelemetrySettingsAppService>();
        services.AddScoped<CaptureActivityAppService>();
        services.AddScoped<IActivityQueryAppService, ActivityQueryAppService>();
        services.AddScoped<IActivityRecordWriter, ActivityRecordWriter>();
        services.AddScoped<IValidator<SaveAgentSessionSettingsRequest>, SaveAgentSessionSettingsRequestValidator>();
        services.AddScoped<IAppearanceSettingsAppService, AppearanceSettingsAppService>();
        services.AddScoped<IAccessKeyAppService, AccessKeyAppService>();
        services.AddScoped<SettingsOverviewAppService>();
        services.AddScoped<InferenceSettingsAppService>();
        services.AddScoped<IValidator<ThemeRequest>, ThemeRequestValidator>();
        services.AddScoped<IValidator<LanguageRequest>, LanguageRequestValidator>();
        services.AddOptions<AppearanceOptions>()
            .Bind(configuration.GetSection("ContextDepot:Appearance"), binder => binder.ErrorOnUnknownConfiguration = true)
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<AppearanceOptions>, AppearanceOptionsValidator>();
        services.AddSingleton<EmbeddingResultValidator>();
        services.AddSingleton<ContextEmbeddingTextBuilder>();
        services.AddSingleton<DocumentEmbeddingTextBuilder>();
        services.AddScoped<EmbeddingGeneratorService>();
        services.AddScoped<SemanticFallbackDecider>();
        services.AddSingleton<SemanticWorkspaceAggregator>();
        services.AddSingleton<HybridCandidateRanker>();
        services.AddScoped<RetrievalDeduplicator>();
        services.AddSingleton<ContextBudgetAllocator>();
        services.AddSingleton<ISecretDetector, HighConfidenceSecretDetector>();
        services.AddSingleton<IProvenancePolicy, ProvenancePolicy>();
        services.AddScoped<ISourceSafetyService, SourceSafetyService>();
        services.AddScoped<ContextDepot.Application.Overview.OverviewAppService>();
        services.AddScoped<ContextDepot.Application.Overview.KnowledgeSearchAppService>();
        services.AddScoped<IWorkspaceAppService, WorkspaceAppService>();
        services.AddScoped<WorkspaceWriter>();
        services.AddScoped<IAgentContextAppService, AgentContextAppService>();
        services.AddScoped<WorkspaceBrowserAppService>();
        services.AddScoped<ContextAppService>();
        services.AddScoped<IContextAppService>(sp => sp.GetRequiredService<ContextAppService>());
        services.AddScoped<Reviews.KnowledgeReviewAppService>();
        services.AddScoped<IContextQueryAppService, ContextQueryAppService>();
        services.AddScoped<IDocumentAppService, DocumentAppService>();
        services.AddScoped<DocumentManagementAppService>();
        services.AddScoped<ContextManagementAppService>();
        services.AddScoped<KnowledgeMoveService>();
        services.AddScoped<IContextBootstrapAppService, ContextBootstrapAppService>();
        services.AddScoped<VectorIndexRepairer>();
        services.AddScoped<IIndexRepairAppService, IndexRepairAppService>();
        return services;
    }
}
