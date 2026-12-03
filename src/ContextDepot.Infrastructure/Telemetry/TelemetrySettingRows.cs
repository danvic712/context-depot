using ContextDepot.Application.Telemetry.Dtos;
using System.Text.Json;
using ContextDepot.Application.Telemetry;
using ContextDepot.Domain.Settings;

namespace ContextDepot.Infrastructure.Telemetry;

internal static class TelemetrySettingRows
{
    private const string EnabledKey = "Telemetry:Enabled";
    private const string EndpointKey = "Telemetry:Endpoint";
    private const string TracesKey = "Telemetry:TracesEnabled";
    private const string MetricsKey = "Telemetry:MetricsEnabled";
    private const string CredentialKey = "Telemetry:ProtectedCredential";
    public const string RevisionKey = "Telemetry:Revision";

    public static string[] Keys { get; } = [EnabledKey, EndpointKey, TracesKey, MetricsKey, RevisionKey, CredentialKey];

    public static StoredTelemetrySettings? Read(IEnumerable<ApplicationSetting> rows)
    {
        var values = rows.ToDictionary(row => row.Key, row => row.ValueJson, StringComparer.Ordinal);
        if (!Keys.All(values.ContainsKey)) return null;
        try
        {
            var result = new StoredTelemetrySettings(JsonSerializer.Deserialize<bool>(values[EnabledKey]),
                ReadOptional(values[EndpointKey]), JsonSerializer.Deserialize<bool>(values[TracesKey]),
                JsonSerializer.Deserialize<bool>(values[MetricsKey]), JsonSerializer.Deserialize<long>(values[RevisionKey]),
                ReadOptional(values[CredentialKey]));
            return result.Revision >= 0 && result.Revision < long.MaxValue &&
                (result.Endpoint is null || TelemetryDestinationPolicy.TryGetBaseAddress(result.Endpoint, out _)) ? result : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // application_settings only accepts JSON strings, numbers and booleans (not JSON null).
    private static string? ReadOptional(string json) => JsonSerializer.Deserialize<string>(json) is { Length: > 0 } text ? text : null;

    public static Dictionary<string, string> Serialize(StoredTelemetrySettings settings) => new(StringComparer.Ordinal)
    {
        [EnabledKey] = JsonSerializer.Serialize(settings.Enabled),
        [EndpointKey] = JsonSerializer.Serialize(settings.Endpoint ?? ""),
        [TracesKey] = JsonSerializer.Serialize(settings.TracesEnabled),
        [MetricsKey] = JsonSerializer.Serialize(settings.MetricsEnabled),
        [RevisionKey] = JsonSerializer.Serialize(settings.Revision),
        [CredentialKey] = JsonSerializer.Serialize(settings.ProtectedCredential ?? "")
    };
}
