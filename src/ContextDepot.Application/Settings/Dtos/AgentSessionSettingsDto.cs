using System.ComponentModel;

namespace ContextDepot.Application.Settings.Dtos;

/// <summary>Application-wide capture and review permissions. The fingerprint key stays on the server.</summary>
public sealed record AgentSessionSettingsDto(
    [property: Description("Whether session memory capture is enabled.")]
    bool Enabled,
    [property: Description("Stored permission to expose authorized conversation excerpts in knowledge review.")]
    bool AllowCaptureEvidence,
    [property: Description("Whether review settings and the protected key are usable. Disclosure also requires allowCaptureEvidence.")]
    bool CaptureEvidenceAvailable);
