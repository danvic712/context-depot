using System.ComponentModel;

namespace ContextDepot.Application.Settings.Dtos;

/// <summary>Set exactly one switch so a stale client cannot overwrite the other permission.</summary>
public sealed record SaveAgentSessionSettingsRequest(
    [property: Description("Enable or disable session memory. Omit when updating review access.")]
    bool? Enabled = null,
    [property: Description("Allow or revoke access to authorized evidence. Omit when updating session memory.")]
    bool? AllowCaptureEvidence = null);
