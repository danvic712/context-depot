using ContextDepot.Application.Telemetry.Dtos;

namespace ContextDepot.Application.Telemetry.Contracts;

/// <summary>Persists the scalar settings with a compare-and-swap revision.</summary>
public interface ITelemetrySettingsRepository
{
    /// <summary>Reads the stored configuration for management and runtime use.</summary>
    Task<StoredTelemetrySettings> GetAsync(CancellationToken cancellationToken);

    /// <summary>Commits an update only if the supplied revision is still current and returns the committed settings and capture policy.</summary>
    Task<TelemetrySettingsCommit> SaveAsync(long revision, Func<StoredTelemetrySettings, StoredTelemetrySettings> update,
        CancellationToken cancellationToken);
}
