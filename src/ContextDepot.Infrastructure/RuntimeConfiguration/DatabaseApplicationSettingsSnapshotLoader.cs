using ContextDepot.Application.Settings.Contracts;
using ContextDepot.Application.Settings.Dtos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextDepot.Infrastructure.RuntimeConfiguration;

public sealed class DatabaseApplicationSettingsSnapshotLoader(
    IServiceScopeFactory scopeFactory,
    DatabaseApplicationSettingsConfigurationProvider configurationProvider,
    DatabaseApplicationSettingsSnapshotBuilder snapshotBuilder,
    ILogger<DatabaseApplicationSettingsSnapshotLoader> logger) : IActivityCollectionSettingsPublisher
{
    private readonly SemaphoreSlim refreshLock = new(1, 1);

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
        Func<CancellationToken, Task<ActivityCollectionSettings>> persist, CancellationToken cancellationToken)
    {
        // Do not allow a scheduled read of the old snapshot to publish after a local save.
        await refreshLock.WaitAsync(cancellationToken);
        try
        {
            var saved = await persist(cancellationToken);
            configurationProvider.PublishActivityCollection(saved.CollectionEnabled);
            return saved;
        }
        finally
        {
            refreshLock.Release();
        }
    }

    private async Task RefreshCoreAsync(CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<string, string?> snapshot;
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ContextDepotDbContext>();
            var records = await db.ApplicationSettings
                .AsNoTracking()
                .Where(setting => !setting.Key.StartsWith(ActivityCollectionSetting.TransitionKeyPrefix))
                .OrderBy(setting => setting.Key)
                .ToArrayAsync(cancellationToken);
            snapshot = snapshotBuilder.Build(records);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!configurationProvider.HasSameSnapshot(snapshot))
        {
            configurationProvider.Publish(snapshot);
            logger.LogInformation(
                "Published a validated database application settings snapshot with {SettingCount} settings.",
                snapshot.Count);
        }

    }
}
