using ContextDepot.Application.Settings.Dtos;
namespace ContextDepot.Application.Settings.Contracts;

/// <summary>Reads and changes the global activity collection setting.</summary>
public interface IActivityCollectionSettingsService
{
    /// <summary>Returns the persistent setting and last transition time.</summary>
    Task<ActivityCollectionSettings> GetAsync(CancellationToken cancellationToken);

    /// <summary>Sets the desired value without creating a transition for an unchanged value.</summary>
    Task<ActivityCollectionSettings> SaveAsync(SaveActivityCollectionRequest request, CancellationToken cancellationToken);
}
