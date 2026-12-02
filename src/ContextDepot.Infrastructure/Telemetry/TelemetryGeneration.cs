using ContextDepot.Application.Telemetry.Dtos;

namespace ContextDepot.Infrastructure.Telemetry;

/// <summary>An immutable snapshot used to fence telemetry from old configurations.</summary>
/// <param name="Settings">The current exporter preferences.</param>
/// <param name="StartedAt">The UTC start of the current exporter generation.</param>
/// <param name="Epoch">The exporter generation used to reject work from an old configuration.</param>
/// <param name="CollectionEnabled">Whether newly entered calls qualify for local activity capture.</param>
/// <param name="IncludeKnowledgeDetails">Whether product spans may include knowledge details.</param>
/// <param name="DisclosureEpoch">The separate generation for the product disclosure policy.</param>
public readonly record struct TelemetryGeneration(StoredTelemetrySettings Settings, DateTimeOffset StartedAt, long Epoch,
    bool CollectionEnabled, bool IncludeKnowledgeDetails, long DisclosureEpoch)
{
    /// <summary>Whether global export and the Traces signal are both enabled.</summary>
    public bool SendsTraces => Settings.Enabled && Settings.TracesEnabled;

    /// <summary>Whether global export and the Metrics signal are both enabled.</summary>
    public bool SendsMetrics => Settings.Enabled && Settings.MetricsEnabled;
}
