using System.ComponentModel;

namespace ContextDepot.Application.AgentSessions.Dtos;

/// <summary>Public candidate decision, without prior knowledge identifiers or source text.</summary>
/// <param name="Index">The zero-based index of the candidate in the original list.</param>
/// <param name="Outcome">The candidate decision. Possible values are created, reused, skipped and rejected.</param>
/// <param name="Reason">The reason for the decision, if recorded. Possible values are same_turn, invalid_evidence, semantic_mismatch, insufficient_support, safety_rejected, conflict, supersedes, refinement, uncertain_relation and recall_incomplete.</param>
public sealed record CaptureCandidateResult(
    [property: Description("The zero-based index of the candidate in the original list.")] int Index,
    [property: Description("The candidate decision. Possible values are created, reused, skipped and rejected.")] string Outcome,
    [property: Description("The reason for the decision, if recorded. Possible values are same_turn, invalid_evidence, semantic_mismatch, insufficient_support, safety_rejected, conflict, supersedes, refinement, uncertain_relation and recall_incomplete.")] string? Reason = null);
