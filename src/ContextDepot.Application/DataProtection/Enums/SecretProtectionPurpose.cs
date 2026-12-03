namespace ContextDepot.Application.DataProtection.Enums;

public enum SecretProtectionPurpose
{
    InferenceProviderApiKey,
    /// <summary>Protects the credential used by the OTLP exporter.</summary>
    TelemetryExportCredential
}
