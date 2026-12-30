using System.ComponentModel;
using System.Text.Json.Serialization;

namespace ContextDepot.Application.Settings.Dtos;

/// <summary>Set exactly one switch so a stale client cannot overwrite other switches.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveAgentSessionSettingsRequest(
    [property: Description("Enable or disable session memory. Omit when updating another switch.")]
    bool? Enabled = null,
    [property: Description("Allow or revoke access to authorized evidence. Omit when updating another switch.")]
    bool? AllowCaptureEvidence = null,
    [property: Description("Match inline project names only to existing authorized workspaces in automatic mode.")]
    bool? EnableInlineProjectRouting = null,
    [property: Description("Send concise, informative summaries for verification.")]
    bool? EnableShortSummaries = null,
    [property: Description("Use model verification to identify decisions. Explicitly unconfirmed proposals are still skipped.")]
    bool? EnableDecisionReview = null,
    [property: Description("Allow spacing and final period differences only when one source sentence matches.")]
    bool? EnableQuoteRecovery = null,
    [property: Description("Let the model select sentence numbers to avoid transcription errors.")]
    bool? EnableEvidenceIds = null,
    [property: Description("Evaluate interface language and index rebuild schedules independently.")]
    bool? EnableIndependentAttributes = null,
    [property: Description("Check unindexed knowledge during capture. This may increase processing time.")]
    bool? EnableVectorGapRecovery = null,
    [property: Description("Allow temporary candidate evidence in Activity. Requires review evidence access.")]
    bool? AllowActivityEvidence = null,
    [property: Description("Allow temporary encrypted retention for workspace confirmation.")]
    bool? EnableWorkspaceRecovery = null,
    [property: Description("Maximum confirmation wait in hours (1–24), bounded by retention.")]
    int? WorkspaceRecoveryHours = null)
{
    /// <summary>Enumerate explicitly supplied switches, including false values.</summary>
    public IEnumerable<(string Field, bool Value)> Changes()
    {
        if (EnableWorkspaceRecovery is bool recover) yield return (nameof(EnableWorkspaceRecovery), recover);
        if (Enabled is bool enabled) yield return (nameof(Enabled), enabled);
        if (AllowCaptureEvidence is bool allowCaptureEvidence) yield return (nameof(AllowCaptureEvidence), allowCaptureEvidence);
        if (EnableInlineProjectRouting is bool enableInlineProjectRouting) yield return (nameof(EnableInlineProjectRouting), enableInlineProjectRouting);
        if (EnableShortSummaries is bool enableShortSummaries) yield return (nameof(EnableShortSummaries), enableShortSummaries);
        if (EnableDecisionReview is bool enableDecisionReview) yield return (nameof(EnableDecisionReview), enableDecisionReview);
        if (EnableQuoteRecovery is bool enableQuoteRecovery) yield return (nameof(EnableQuoteRecovery), enableQuoteRecovery);
        if (EnableEvidenceIds is bool enableEvidenceIds) yield return (nameof(EnableEvidenceIds), enableEvidenceIds);
        if (EnableIndependentAttributes is bool enableIndependentAttributes) yield return (nameof(EnableIndependentAttributes), enableIndependentAttributes);
        if (AllowActivityEvidence is bool allow) yield return (nameof(AllowActivityEvidence), allow);
        if (EnableVectorGapRecovery is bool enableVectorGapRecovery) yield return (nameof(EnableVectorGapRecovery), enableVectorGapRecovery);
    }
}
