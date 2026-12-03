using System.ComponentModel;

namespace ContextDepot.Application.Telemetry.Dtos;

/// <summary>Stored system telemetry preferences, not proof of delivery.</summary>
/// <param name="Enabled">Whether the exporter is configured to send.</param>
/// <param name="Endpoint">The HTTPS base address, or null when unset.</param>
/// <param name="TracesEnabled">Whether Traces are selected for export.</param>
/// <param name="MetricsEnabled">Whether Metrics are selected for export.</param>
/// <param name="HasCredential">Whether an export credential is stored, without revealing it.</param>
/// <param name="Revision">The configuration revision required when saving an update.</param>
public sealed record TelemetrySettings(
    [property: Description("Whether the global OTLP exporter is configured to send.")] bool Enabled,
    [property: Description("Approved HTTPS base address, or null when unset.")] string? Endpoint,
    [property: Description("Whether the Traces signal is selected.")] bool TracesEnabled,
    [property: Description("Whether the Metrics signal is selected.")] bool MetricsEnabled,
    [property: Description("Whether an export credential is stored. The credential is never returned.")] bool HasCredential,
    [property: Description("The configuration revision required for an update.")] long Revision);
