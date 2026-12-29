using ContextDepot.Application.Shared.Exceptions;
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
    TelemetryRuntimeState? telemetry = null) : IActivityCollectionSettingsPublisher, ITelemetrySettingsPublisher, IAgentSessionSettingsPublisher
{
    private readonly SemaphoreSlim refreshLock = new(1, 1);

    // Scheduled reads and local writes must publish in order, even when a caller cancels.
    private async ValueTask<RefreshLease> LockAsync(CancellationToken cancellationToken)
    {
        await refreshLock.WaitAsync(cancellationToken);
        return new(refreshLock);
    }

    private readonly struct RefreshLease(SemaphoreSlim gate) : IDisposable
    {
        public void Dispose() => gate.Release();
    }

    /// <inheritdoc />
    public async Task SaveAndPublishSessionAsync(SaveAgentSessionSettingsRequest request,
        Func<CancellationToken, Task> persist, CancellationToken cancellationToken)
    {
        using var lease = await LockAsync(cancellationToken);
        if (request.WorkspaceRecoveryHours is int hours)
        {
            await persist(cancellationToken);
            configurationProvider.PublishSessionMemory(Repositories.AgentSessionSettingsRepository.HoursKey, hours);
            return;
        }
        var (keyName, enabled) = Repositories.AgentSessionSettingsRepository.Setting(request);
        if (keyName == Repositories.AgentSessionSettingsRepository.ActivityEvidenceKey && !enabled)
        {
            // A lost write acknowledgement must not leave disclosure enabled locally.
            configurationProvider.PublishSessionMemory(keyName, false);
            await persist(cancellationToken);
            return;
        }
        if (keyName != ReviewEvidenceSettings.EnabledKey)
        {
            await persist(cancellationToken);
            configurationProvider.PublishSessionMemory(keyName, enabled);
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var review = scope.ServiceProvider.GetRequiredService<ReviewEvidenceSettings>();
        if (request.AllowCaptureEvidence == true)
        {
            var db = scope.ServiceProvider.GetRequiredService<ContextDepotDbContext>();
            var key = await SessionSettingsStorage.ExecuteAsync(() => review.Keys.ReadAsync(db, cancellationToken), cancellationToken);
            if (key is null)
            {
                review.Authorize(null);
                throw new ContextDepotApplicationException(ApplicationErrorCodes.InvalidRequest);
            }
            await persist(cancellationToken);
            review.Authorize(key);
            return;
        }

        // A lost acknowledgement can mean that the revocation already committed.
        review.Authorize(null);
        await persist(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<ActivityCollectionSettings> SaveAndPublishAsync(
        Func<CancellationToken, Task<(ActivityCollectionSettings Settings, long DisclosureRevision)>> persist, CancellationToken cancellationToken)
    {
        using var lease = await LockAsync(cancellationToken);
        var saved = await persist(cancellationToken);
        telemetry?.Publish(capture: new ActivityCapturePolicy(saved.Settings.CollectionEnabled, saved.Settings.IncludeKnowledgeDetails, saved.DisclosureRevision));
        configurationProvider.PublishActivityCollection(saved.Settings);
        return saved.Settings;
    }

    /// <inheritdoc />
    public async Task<StoredTelemetrySettings> SaveAndPublishTelemetryAsync(
        Func<CancellationToken, Task<TelemetrySettingsCommit>> persist, CancellationToken cancellationToken)
    {
        using var lease = await LockAsync(cancellationToken);
        var saved = await persist(cancellationToken);
        telemetry?.Publish(saved.Settings, new ActivityCapturePolicy(saved.CollectionEnabled, saved.IncludeKnowledgeDetails, saved.DisclosureRevision));
        return saved.Settings;
    }

    /// <summary>Refresh all database-backed runtime settings.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        using var lease = await LockAsync(cancellationToken);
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
            scope.ServiceProvider.GetRequiredService<ReviewEvidenceSettings>().Publish(records);
            snapshot = snapshotBuilder.Build(records.Where(row =>
                !TelemetrySettingRows.Keys.Contains(row.Key) && !ReviewEvidenceSettings.Owns(row.Key)));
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
