using ContextDepot.Infrastructure.Telemetry;

namespace ContextDepot.Telemetry;

internal readonly record struct ExportFence(long Epoch, bool Metrics = false, long? DisclosureEpoch = null)
{
    public bool Matches(TelemetryGeneration value) => Epoch == value.Epoch && (Metrics ? value.SendsMetrics : value.SendsTraces) &&
        (DisclosureEpoch is null || DisclosureEpoch == value.DisclosureEpoch);
}
