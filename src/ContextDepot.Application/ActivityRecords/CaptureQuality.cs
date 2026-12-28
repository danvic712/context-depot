namespace ContextDepot.Application.ActivityRecords;

/// <summary>Public filters for committed outcomes only.</summary>
public static class CaptureQuality
{
    /// <summary>Stable reason identifiers accepted by session queries.</summary>
    public static IReadOnlyList<string> Codes { get; } = [
        "skipped.conflict",
        "skipped.supersedes",
        "skipped.refinement",
        "skipped.uncertain_relation",
        "skipped.recall_incomplete",
        "rejected.invalid_evidence",
        "rejected.semantic_mismatch",
        "rejected.insufficient_support",
        "rejected.safety_rejected",
        "turn.empty",
        "turn.noEligible",
        "turn.noMatch",
        "turn.ambiguous",
        "turn.protected",
        "turn.incomplete",
        "turn.retry_exhausted",
        "turn.content_unavailable",
        "turn.invalid_routing_response",
        "turn.invalid_extraction_response",
        "turn.invalid_verification_response",
        "turn.chat_unavailable",
        "turn.routing_timeout",
        "turn.routing_provider_rejected",
        "turn.routing_unavailable",
        "turn.knowledge_changed"
    ];
}
