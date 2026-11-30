using ContextDepot.Application.Settings.Contracts;
using ContextDepot.Application.Settings.Dtos;

namespace ContextDepot.Application.Settings;

/// <summary>Reads and updates the global activity collection setting.</summary>
public sealed class ActivityCollectionSettingsAppService(
    IActivityCollectionSettingsRepository repository, IActivityCollectionSettingsPublisher publisher)
    : IActivityCollectionSettingsService
{
    /// <inheritdoc />
    public Task<ActivityCollectionSettings> GetAsync(CancellationToken cancellationToken) =>
        repository.GetAsync(cancellationToken);

    /// <inheritdoc />
    public Task<ActivityCollectionSettings> SaveAsync(bool collectionEnabled, CancellationToken cancellationToken) =>
        publisher.SaveAndPublishAsync(token => repository.SaveAsync(collectionEnabled, token), cancellationToken);
}
