using ContextDepot.Application.Settings.Dtos;

namespace ContextDepot.Application.Settings.Contracts;

/// <summary>Persists the current collection decision together with its historical changes.</summary>
public interface IActivityCollectionSettingsRepository
{
    /// <summary>Returns the persisted setting and the time of the last actual change, if any.</summary>
    Task<ActivityCollectionSettings> GetAsync(CancellationToken cancellationToken);

    /// <summary>Compares and persists an actual change and its transition within one serialized transaction; returns the internal disclosure revision with the public settings.</summary>
    Task<(ActivityCollectionSettings Settings, long DisclosureRevision)> SaveAsync(SaveActivityCollectionRequest request, CancellationToken cancellationToken);
}
