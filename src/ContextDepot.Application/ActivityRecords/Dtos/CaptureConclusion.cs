using ContextDepot.Application.AgentSessions.Dtos;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Safe outcome codes and candidate counts at the time the capture completed.</summary>
public sealed record CaptureConclusion(string Status, string? Reason = null, DateTimeOffset? CompletedAt = null,
    int? CreatedCount = null, int? ReusedCount = null, CaptureCandidateResult[]? Candidates = null);
