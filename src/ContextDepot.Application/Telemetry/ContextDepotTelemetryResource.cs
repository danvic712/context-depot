using System.Reflection;
using System.Text.Json;
using ContextDepot.Domain.Telemetry;

namespace ContextDepot.Application.Telemetry;

/// <summary>The common service resource for local product spans and the Host's telemetry.</summary>
public static class ContextDepotTelemetryResource
{
    /// <summary>The OTLP service name for this application.</summary>
    public const string ServiceName = "context-depot";

    /// <summary>The service version from build metadata, not deployment or request input.</summary>
    public static string ServiceVersion { get; } = typeof(ContextDepotTelemetryResource).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;

    /// <summary>The canonical serialized OTLP Resource.</summary>
    public static string Resource { get; } = JsonSerializer.Serialize(new
    {
        attributes = new[]
        {
            OtlpAttribute.Text("service.name", ServiceName),
            OtlpAttribute.Text("service.version", ServiceVersion)
        }
    });
}
