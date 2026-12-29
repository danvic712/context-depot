using ContextDepot.Application.ActivityRecords.Dtos;
using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.AgentSessions.Dtos;

namespace ContextDepot.Infrastructure.ActivityRecords;

/// <summary>A deduplicated, metadata-only projection. Session grouping identifiers never enter the Web contract.</summary>
internal sealed class CaptureReadRow
{
    public Guid Id { get; init; }
    public Guid? RouteId { get; init; }
    public Guid? UserId { get; init; }
    public Guid? AssistantId { get; init; }
    public Guid KeyId { get; init; }
    public Guid? WorkspaceId { get; init; }
    public string? Label { get; init; }
    public required string GroupId { get; init; }
    public required string Source { get; init; }
    public required string Status { get; init; }
    public required string Slots { get; init; }
    public string? Code { get; init; }
    public string? Stage { get; init; }
    public string? InitialRouting { get; init; }
    public string? RecoveryAction { get; init; }
    public string? Routing { get; init; }
    public bool HasUser { get; init; }
    public bool HasAssistant { get; init; }
    public bool Waiting { get; init; }
    public DateTimeOffset Received { get; init; }
    public DateTimeOffset Expires { get; init; }
    public DateTimeOffset? Completed { get; init; }
    public DateTimeOffset? Retry { get; init; }
    public int Created { get; init; }
    public int Reused { get; init; }
    public int Excluded { get; init; }

    internal static CaptureCandidateResult Candidate(string slot, int i) =>
        slot switch
        {
            "created" or "reused" => new CaptureCandidateResult(i, slot),
            CaptureReason.SameTurn => new(i, "reused", slot),
            CaptureReason.InvalidEvidence or CaptureReason.SemanticMismatch or CaptureReason.InsufficientSupport
                or CaptureReason.SafetyRejected => new(i, "rejected", slot),
            CaptureReason.Conflict or CaptureReason.Supersedes or CaptureReason.Refinement or CaptureReason.UncertainRelation
                or CaptureReason.RecallIncomplete => new(i, "skipped", slot),
            _ => throw new InvalidOperationException()
        };

    internal static bool PublicFailure(string? code) => code is
        "retry_exhausted" or "content_unavailable" or "invalid_routing_response" or "invalid_extraction_response"
        or "invalid_verification_response" or "chat_unavailable" or "routing_timeout" or "routing_provider_rejected"
        or "routing_unavailable" or "knowledge_changed";

    internal CaptureConclusion Conclusion()
    {
        var candidates = Slots.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Candidate).ToArray();
        var reason = candidates.Length > 0 && candidates.All(c => c.Reason == candidates[0].Reason)
            ? candidates[0].Reason
            : Status == "failed" && PublicFailure(Code) ? Code : null;
        var known = !Waiting && Status is not ("unknown" or "failed");
        return new(Status, reason, Waiting ? null : Completed, known ? Created : null, known ? Reused : null,
            candidates.Length == 0 ? null : candidates);
    }
}
