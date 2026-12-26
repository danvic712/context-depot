using ContextDepot.Application.ActivityRecords.Dtos;
using ContextDepot.Application.AgentSessions;

namespace ContextDepot.Infrastructure.ActivityRecords;

/// <summary>Only this allowlist survives completion. Scope is checked again on every read.</summary>
internal sealed record CaptureSnapshot(int Version, string Scope, Guid? WorkspaceId, CaptureConclusion Result)
{
    // Persisted metadata is not a trusted source of arbitrary public status or reason strings.
    internal bool IsValid()
    {
        if (Result.Candidates is not { Length: > 0 } candidates)
        {
            if ((Result.CreatedCount ?? 0) != 0 || (Result.ReusedCount ?? 0) != 0)
                return false;
            return Result.Status == "failed"
                ? Result.Reason is null || CaptureReadRow.PublicFailure(Result.Reason)
                : Result.Reason is null && Result.Status is "unknown" or "protected" or "expired" or "incomplete"
                    or "noMatch" or "ambiguous" or "noEligible" or "empty" or "disabledAtAdmission" or "skippedAtAdmission";
        }
        if (candidates.Length > 3) return false;
        var created = 0;
        var reused = 0;
        for (var i = 0; i < candidates.Length; i++)
        {
            var candidate = candidates[i];
            if (candidate is null || (candidate.Reason ?? candidate.Outcome) is not { } slot ||
                CaptureReadRow.Candidate(slot, i) != candidate) return false;
            // A same-turn reuse must refer to an earlier creation or independent reuse.
            if (candidate.Reason == CaptureReason.SameTurn && created + reused == 0) return false;
            if (candidate.Outcome == "created") created++;
            if (candidate.Outcome == "reused") reused++;
        }
        var status = created > 0 ? "created" : reused == 0 ? "noneAccepted" :
            reused == candidates.Length ? "reuseOnly" : "reuseWithExclusions";
        return Result.Status == status && Result.CreatedCount == created && Result.ReusedCount == reused
            && (Result.Reason is null || candidates.All(c => c.Reason == Result.Reason));
    }
}
