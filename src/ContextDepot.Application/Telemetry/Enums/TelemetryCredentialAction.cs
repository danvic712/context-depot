namespace ContextDepot.Application.Telemetry.Enums;

/// <summary>How to update the stored OTLP credential.</summary>
public enum TelemetryCredentialAction
{
    /// <summary>Retains the credential when the endpoint is unchanged.</summary>
    Keep,

    /// <summary>Replaces the credential with the supplied value.</summary>
    Replace,

    /// <summary>Removes any stored credential.</summary>
    Clear
}
