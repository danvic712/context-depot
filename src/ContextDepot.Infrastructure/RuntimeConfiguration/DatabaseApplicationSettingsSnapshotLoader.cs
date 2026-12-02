using ContextDepot.Application.Settings.Contracts;
using ContextDepot.Application.Settings.Dtos;
using ContextDepot.Application.Telemetry.Contracts;
using ContextDepot.Application.Telemetry.Dtos;
using ContextDepot.Infrastructure.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextDepot.Infrastructure.RuntimeConfiguration;

/// <summary>Validates and publishes DB-backed configuration and serializes local saves with refreshes.</summary>
public sealed class DatabaseApplicationSettingsSnapshotLoader(
    IServiceScopeFactory scopeFactory,
    DatabaseApplicationSettingsConfigurationProvider configurationProvider,
    DatabaseApplicationSettingsSnapshotBuilder snapshotBuilder,
    ILogger<DatabaseApplicationSettingsSnapshotLoader> logger,
    TelemetryRuntimeState? telemetry = null) : IActivityCollectionSettingsPublisher, ITelemetrySettingsPublisher
{
    private readonly SemaphoreSlim refreshLock = new(1, 1);

    /// <summary>Refreshes both runtime snapshots, preserving the published state when validation fails.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        await refreshLock.WaitAsync(cancellationToken);
        try
        {
            await RefreshCoreAsync(cancellationToken);
        }
        finally
        {
            refreshLock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<ActivityCollectionSettings> SaveAndPublishAsync(
        Func<CancellationToken, Task<(ActivityCollectionSettings Settings, long DisclosureRevision)>> persist, CancellationToken cancellationToken)
    {
        // Do not allow a scheduled read of the old snapshot to publish after a local save.
        await refreshLock.WaitAsync(cancellationToken);
        try
        {
            var saved = await persist(cancellationToken);
            telemetry?.Publish(capture: new ActivityCapturePolicy(saved.Settings.CollectionEnabled, saved.Settings.IncludeKnowledgeDetails, saved.DisclosureRevision));
            configurationProvider.PublishActivityCollection(saved.Settings);
            return saved.Settings;
        }
        finally
        {
            refreshLock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<StoredTelemetrySettings> SaveAndPublishTelemetryAsync(
        Func<CancellationToken, Task<TelemetrySettingsCommit>> persist, CancellationToken cancellationToken)
    {
        await refreshLock.WaitAsync(cancellationToken);
        try
        {
            var saved = await persist(cancellationToken);
            telemetry?.Publish(saved.Settings, new ActivityCapturePolicy(saved.CollectionEnabled, saved.IncludeKnowledgeDetails, saved.DisclosureRevision));
            return saved.Settings;
        }
        finally
        {
            refreshLock.Release();
        }
    }

    private async Task RefreshCoreAsync(CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<string, string?> snapshot;
        StoredTelemetrySettings telemetrySettings;
        ActivityCapturePolicy activity;
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ContextDepotDbContext>();
            var records = await db.ApplicationSettings
                .AsNoTracking()
                .Where(setting => !setting.Key.StartsWith(ActivityCollectionSetting.TransitionKeyPrefix))
                .OrderBy(setting => setting.Key)
                .ToArrayAsync(cancellationToken);
            snapshot = snapshotBuilder.Build(records.Where(row => !TelemetrySettingRows.Keys.Contains(row.Key)));
            activity = ActivityCapturePolicy.Read(records);
            // A malformed OTLP setting fails closed without breaking other runtime settings.
            telemetrySettings = TelemetrySettingRows.Read(records.Where(row => TelemetrySettingRows.Keys.Contains(row.Key)))
                ?? StoredTelemetrySettings.Default;
        }

        cancellationToken.ThrowIfCancellationRequested();
        telemetry?.Publish(telemetrySettings, activity);
        if (!configurationProvider.HasSameSnapshot(snapshot))
        {
            configurationProvider.Publish(snapshot);
            logger.LogInformation(
                "Published a validated database application settings snapshot with {SettingCount} settings.",
                snapshot.Count);
        }
    }
}
