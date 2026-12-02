using ContextDepot.Application.Settings.Dtos;

namespace ContextDepot.Application.Settings.Contracts;

/// <summary>Orders local activity setting writes with runtime configuration publication.</summary>
public interface IActivityCollectionSettingsPublisher
{
    /// <summary>Persists a setting and publishes the confirmed value to this host.</summary>
    Task<ActivityCollectionSettings> SaveAndPublishAsync(
        Func<CancellationToken, Task<(ActivityCollectionSettings Settings, long DisclosureRevision)>> persist, CancellationToken cancellationToken);
}
