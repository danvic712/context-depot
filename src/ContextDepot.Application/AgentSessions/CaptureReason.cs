namespace ContextDepot.Application.AgentSessions;

/// <summary>Stable wire and storage codes shared by candidate receipts, review and aggregate reporting.</summary>
public static class CaptureReason
{
    public const string InvalidEvidence = "invalid_evidence";
    public const string SemanticMismatch = "semantic_mismatch";
    public const string InsufficientSupport = "insufficient_support";
    public const string SafetyRejected = "safety_rejected";
    public const string Conflict = "conflict";
    public const string Supersedes = "supersedes";
    public const string Refinement = "refinement";
    public const string UncertainRelation = "uncertain_relation";
    public const string RecallIncomplete = "recall_incomplete";
    public const string SameTurn = "same_turn";
}
