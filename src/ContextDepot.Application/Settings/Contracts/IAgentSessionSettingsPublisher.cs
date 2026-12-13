using ContextDepot.Application.Settings.Dtos;

namespace ContextDepot.Application.Settings.Contracts;

/// <summary>Serializes changes to session settings with publication of scheduled snapshots.</summary>
public interface IAgentSessionSettingsPublisher
{
    /// <summary>Publish a confirmed change without waiting for a subsequent database refresh.</summary>
    Task SaveAndPublishSessionAsync(SaveAgentSessionSettingsRequest request,
        Func<CancellationToken, Task> persist, CancellationToken cancellationToken);
}
