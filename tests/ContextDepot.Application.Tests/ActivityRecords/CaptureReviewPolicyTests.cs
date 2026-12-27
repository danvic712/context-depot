using ContextDepot.Application.ActivityRecords;
using ContextDepot.Application.ActivityRecords.Dtos;
using ContextDepot.Application.Reviews;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Domain.Reviews;

namespace ContextDepot.Application.Tests.ActivityRecords;

public sealed class CaptureReviewPolicyTests
{
    [Theory]
    [InlineData("skipped", "conflict", true)]
    [InlineData("skipped", "unknown", false)]
    [InlineData("rejected", "conflict", false)]
    [InlineData("created", null, false)]
    public void Discovery_requires_a_recognized_skipped_decision(string outcome, string? reason, bool eligible) =>
        Assert.Equal(eligible, CaptureReviewPolicy.CanReview(new(0, outcome, reason)));

    [Theory]
    [InlineData(30, 90, 60, 30)]
    [InlineData(90, 30, 60, 30)]
    [InlineData(90, 60, 30, 30)]
    [InlineData(0, 90, 60, 0)]
    [InlineData(90, 0, 60, 0)]
    [InlineData(90, 60, 0, 0)]
    public void Link_and_display_share_the_earliest_evidence_deadline(int issue, int source, int turn, int expected)
    {
        var now = DateTimeOffset.UnixEpoch;
        DateTimeOffset? sealedUntil = null;
        var state = CaptureReviewPolicy.Linked(new ReviewIssue { Status = "open", EvidenceExpiresAt = now.AddSeconds(issue) },
            new("available", [], now.AddSeconds(source)), now, now.AddSeconds(turn), until =>
            {
                sealedUntil = until;
                return "sealed";
            });
        Assert.Equal(expected == 0 ? "unavailable" : "linked", state.State);
        Assert.Equal(expected == 0 ? null : now.AddSeconds(expected), sealedUntil);
        Assert.Equal(sealedUntil, state.Until);
    }

    [Fact]
    public void Confirmation_cannot_switch_to_a_different_group()
    {
        var issue = new ReviewIssue { Fingerprint = "verified", CandidateIndices = [0, 2] };
        var basis = ReviewPolicy.Hash(new { issue.Fingerprint, issue.CandidateIndices });
        var pending = CaptureReviewPolicy.Pending(issue, basis, (id, _) => id.ToString());
        Assert.Equal("eligible", pending.State);
        Assert.Equal(pending.RequestId.ToString(), pending.RequestRef);
        issue.CandidateIndices = [0, 1];
        var result = CaptureReviewPolicy.Pending(issue, basis, (_, _) => throw new InvalidOperationException());
        Assert.Equal("unavailable", result.State);
        Assert.Null(result.RequestRef);
    }

    [Fact]
    public async Task Resolve_and_replay_never_run_discovery()
    {
        var id = Guid.NewGuid();
        var linked = new CaptureReview("linked", ReviewRef: "sealed");
        Task<(bool, CaptureReview)> Unexpected() => throw new InvalidOperationException();
        Assert.Equal(id, new CaptureReviewSession(linked, id, id, Unexpected).Resolve().IssueId);
        Assert.Equal(linked, (await new CaptureReviewSession(linked, null, id, Unexpected).SubmitAsync()).Review);
        var error = Assert.Throws<ContextDepotApplicationException>(() =>
            new CaptureReviewSession(linked, Guid.NewGuid(), id, Unexpected).Resolve());
        Assert.Equal(ApplicationErrorCodes.AgentCallNotFound, error.ErrorCode);
        await Assert.ThrowsAsync<ContextDepotApplicationException>(() =>
            new CaptureReviewSession(new("unavailable"), null, null, Unexpected).SubmitAsync());
    }

    [Fact]
    public async Task Discovery_requires_a_verified_link_before_reporting_success()
    {
        var result = await new CaptureReviewSession(new("eligible"), null, null,
            () => Task.FromResult((true, new CaptureReview("linked", ReviewRef: "sealed")))).SubmitAsync();
        Assert.Equal("created", result.Outcome);
        Assert.Equal("sealed", result.Review?.ReviewRef);
        var error = await Assert.ThrowsAsync<ContextDepotApplicationException>(() =>
            new CaptureReviewSession(new("eligible"), null, null,
                () => Task.FromResult((true, new CaptureReview("unavailable")))).SubmitAsync());
        Assert.Equal(ApplicationErrorCodes.ContextConcurrencyConflict, error.ErrorCode);
    }
}
