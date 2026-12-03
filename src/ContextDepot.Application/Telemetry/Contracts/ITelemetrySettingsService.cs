using ContextDepot.Application.Telemetry.Dtos;

namespace ContextDepot.Application.Telemetry.Contracts;

/// <summary>Reads and saves the installation-wide OTLP configuration.</summary>
public interface ITelemetrySettingsService
{
    /// <summary>Reads the current preferences without revealing credentials.</summary>
    Task<TelemetrySettings> GetAsync(CancellationToken cancellationToken);

    /// <summary>Validates and saves the preferences at the supplied revision.</summary>
    Task<TelemetrySettings> SaveAsync(SaveTelemetrySettingsRequest request, CancellationToken cancellationToken);
}
