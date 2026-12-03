namespace ContextDepot.Application.Telemetry.Dtos;

/// <summary>Persisted telemetry settings; the protected value is only for runtime delivery.</summary>
/// <param name="Enabled">Whether global export is enabled.</param>
/// <param name="Endpoint">The HTTPS base address, or null when unset.</param>
/// <param name="TracesEnabled">Whether Traces are selected.</param>
/// <param name="MetricsEnabled">Whether Metrics are selected.</param>
/// <param name="Revision">The persisted compare-and-swap revision.</param>
/// <param name="ProtectedCredential">The protected export credential, or null if none is stored.</param>
public sealed record StoredTelemetrySettings(bool Enabled, string? Endpoint, bool TracesEnabled, bool MetricsEnabled,
    long Revision, string? ProtectedCredential)
{
    /// <summary>The disabled fallback used when no valid exporter configuration is available.</summary>
    public static StoredTelemetrySettings Default { get; } = new(false, null, true, true, 0, null);

    /// <summary>Returns the management representation without the protected credential.</summary>
    public TelemetrySettings ToDto() => new(Enabled, Endpoint, TracesEnabled, MetricsEnabled, ProtectedCredential is not null, Revision);

    /// <summary>Returns the type name without rendering settings or protected credentials.</summary>
    public override string ToString() => nameof(StoredTelemetrySettings);
}
