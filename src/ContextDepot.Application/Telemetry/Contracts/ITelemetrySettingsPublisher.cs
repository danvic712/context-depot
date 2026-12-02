using ContextDepot.Application.Telemetry.Dtos;

namespace ContextDepot.Application.Telemetry.Contracts;

/// <summary>Orders a local telemetry commit and its publication with scheduled configuration refresh.</summary>
public interface ITelemetrySettingsPublisher
{
    /// <summary>Invokes the commit and publishes its runtime state before allowing a scheduled refresh to proceed.</summary>
    Task<StoredTelemetrySettings> SaveAndPublishTelemetryAsync(Func<CancellationToken, Task<TelemetrySettingsCommit>> persist,
        CancellationToken cancellationToken);
}
