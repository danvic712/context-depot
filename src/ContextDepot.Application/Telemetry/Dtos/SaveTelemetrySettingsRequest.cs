using System.ComponentModel;
using System.Text.Json.Serialization;
using ContextDepot.Application.Telemetry.Enums;

namespace ContextDepot.Application.Telemetry.Dtos;

/// <summary>Replaces the system telemetry settings at a specific revision.</summary>
public sealed record SaveTelemetrySettingsRequest
{
    /// <summary>Whether to send telemetry.</summary>
    [JsonRequired, Description("Whether to send telemetry.")]
    public bool Enabled { get; init; }

    /// <summary>HTTPS base address with optional prefix; no /v1/traces or /v1/metrics suffix.</summary>
    [Description("HTTPS base address with optional prefix; no /v1/traces or /v1/metrics suffix.")]
    public string? Endpoint { get; init; }

    /// <summary>Whether to send Traces.</summary>
    [JsonRequired, Description("Whether to send Traces.")]
    public bool TracesEnabled { get; init; }

    /// <summary>Whether to send Metrics.</summary>
    [JsonRequired, Description("Whether to send Metrics.")]
    public bool MetricsEnabled { get; init; }

    /// <summary>The revision returned by the most recent read.</summary>
    [JsonRequired, Description("The revision returned by the most recent read.")]
    public long Revision { get; init; }

    /// <summary>keep (default), replace, or clear. An existing credential cannot be kept when changing the endpoint.</summary>
    [Description("keep (default), replace, or clear. An existing credential cannot be kept when changing the endpoint.")]
    public TelemetryCredentialAction CredentialAction { get; init; }

    /// <summary>Write-only value of the deployment-configured authentication header; accepted only with replace.</summary>
    [Description("Write-only value of the deployment-configured authentication header; accepted only with replace.")]
    public string? Credential { get; init; }

    /// <summary>Returns the type name without rendering the request credential.</summary>
    public override string ToString() => nameof(SaveTelemetrySettingsRequest);
}
