using System.ComponentModel;

namespace ContextDepot.Application.Settings.Dtos;

/// <summary>Application-wide capture and review permissions. The fingerprint key stays on the server.</summary>
public sealed record AgentSessionSettingsDto(
    [property: Description("Whether session memory capture is enabled.")]
    bool Enabled,
    [property: Description("Stored permission to expose authorized conversation excerpts in knowledge review.")]
    bool AllowCaptureEvidence,
    [property: Description("Whether review settings and the protected key are usable. Disclosure also requires allowCaptureEvidence.")]
    bool CaptureEvidenceAvailable,
    [property: Description("Whether automatic routing can match inline project names to existing authorized workspaces.")]
    bool EnableInlineProjectRouting = false,
    [property: Description("Send concise, informative summaries for verification.")]
    bool EnableShortSummaries = false,
    [property: Description("Use model verification to identify decisions. Explicitly unconfirmed proposals are still skipped.")]
    bool EnableDecisionReview = false,
    [property: Description("Allow spacing and final period differences only when one source sentence matches.")]
    bool EnableQuoteRecovery = false,
    [property: Description("Let the model select sentence numbers to avoid transcription errors.")]
    bool EnableEvidenceIds = false,
    [property: Description("Evaluate interface language and index rebuild schedules independently.")]
    bool EnableIndependentAttributes = false,
    [property: Description("Check unindexed knowledge during capture. This may increase processing time.")]
    bool EnableVectorGapRecovery = false,
    [property: Description("Allow temporary candidate evidence in Activity. Requires review evidence access.")]
    bool AllowActivityEvidence = false,
    [property: Description("Allow temporary encrypted retention for workspace confirmation.")]
    bool EnableWorkspaceRecovery = false,
    [property: Description("Maximum confirmation wait in hours (1–24), bounded by retention.")]
    int WorkspaceRecoveryHours = 24);
