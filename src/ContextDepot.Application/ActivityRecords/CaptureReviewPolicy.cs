using ContextDepot.Application.ActivityRecords.Dtos;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.Reviews;
using ContextDepot.Application.Reviews.Dtos;
using ContextDepot.Domain.Reviews;

namespace ContextDepot.Application.ActivityRecords;

/// <summary>Determines which verified candidates may be submitted or opened from activity.</summary>
public static class CaptureReviewPolicy
{
    /// <summary>Only skipped decisions can participate in review discovery.</summary>
    public static bool CanReview(CaptureCandidateResult decision) =>
        decision.Outcome == "skipped" && CaptureQuality.Codes.Contains("skipped." + decision.Reason);

    /// <summary>Authorize one exact group without accepting a replacement basis during confirmation.</summary>
    public static CaptureReview Pending(ReviewIssue pending, string? expectedBasis, Func<Guid, string, string> seal)
    {
        var basis = ReviewPolicy.Hash(new { pending.Fingerprint, pending.CandidateIndices });
        if (expectedBasis != null && expectedBasis != basis) return new("unavailable");
        var id = Guid.NewGuid();
        return new("eligible", RequestRef: seal(id, basis), CandidateIndices: pending.CandidateIndices, RequestId: id);
    }

    /// <summary>Never extend either the originating turn or the linked issue's evidence lifetime.</summary>
    public static CaptureReview Linked(ReviewIssue issue, ReviewEvidence evidence, DateTimeOffset now,
        DateTimeOffset until, Func<DateTimeOffset, string> seal)
    {
        if (evidence.State != "available" || issue.EvidenceExpiresAt is not { } expires ||
            evidence.ExpiresAt is not { } source) return new("unavailable");
        if (expires < until) until = expires;
        if (source < until) until = source;
        if (until <= now) return new("unavailable");
        var status = ReviewPolicy.Status(issue, now);
        return new("linked", status, seal(until), SnoozedUntil: status == "snoozed" ? issue.RemindAt : null,
            AsOf: now, Until: until);
    }
}
