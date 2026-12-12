using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.AgentSessions.Enums;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Domain.AgentSessions;
using ContextDepot.Domain.Contexts;
using ContextDepot.Domain.Contexts.Enums;

namespace ContextDepot.Application.Tests.AgentSessions;

public sealed class CaptureTurnWorkflowTests
{
    private const string Text = "Orders must use UTC.";
    private static readonly ValidatedMemoryCandidate Candidate = new(0, "fact", "orders.time", Text, [new(0, Text.Length, Text)]);
    private readonly CapturedTurn turn = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
        DateTimeOffset.UtcNow.AddMinutes(1), Text, "OK", Plan: new(ValidatedExtractionPlan.CurrentVersion, [Candidate]));
    private readonly Dictionary<int, PreparedCaptureContext> items = new()
    {
        [0] = new(new ContextItem(Guid.NewGuid(), Guid.NewGuid(), ContextKind.Fact, "orders.time", null, Text, DateTimeOffset.UtcNow))
    };
    private readonly Dictionary<int, string> verdicts = [];
    private static Task<CaptureCandidateOutcome> New(ValidatedMemoryCandidate item, bool vectors) =>
        Task.FromResult(new CaptureCandidateOutcome(item.Index, "created"));

    [Fact]
    public async Task Stale_revision_repeats_recall_without_repeating_verification()
    {
        var checks = 0;
        var commits = 0;
        Task<CaptureProcessingResult> Run() => CaptureTurnWorkflow.RunAsync(turn, items, verdicts, false, false,
            (item, _) => Task.FromResult(commits == 0 ? new CaptureCandidateOutcome(0, "created") :
                new CaptureCandidateOutcome(0, "skipped", Reason: "conflict")),
            pending =>
            {
                checks++;
                verdicts[Assert.Single(pending).Index] = "supported";
                return Task.FromResult<BudgetReservation?>(null);
            }, rows =>
            {
                if (++commits == 1)
                    return Task.FromResult(new CaptureProcessingResult(SessionCaptureDisposition.Retry, null, "knowledge_changed"));
                Assert.Equal("conflict", Assert.Single(rows).Reason);
                return Task.FromResult(new CaptureProcessingResult(SessionCaptureDisposition.Completed, "skipped_no_new_memory"));
            });
        Assert.Equal("knowledge_changed", (await Run()).LastErrorCode);
        Assert.Equal("skipped_no_new_memory", (await Run()).ResultCode);
        Assert.Equal(1, checks);
    }

    [Fact]
    public async Task Search_outage_retries_then_uses_conservative_lexical_result()
    {
        verdicts[0] = "supported";
        Task<CaptureProcessingResult> Run(bool last) => CaptureTurnWorkflow.RunAsync(turn, items, verdicts, true, last,
            (item, vectors) => vectors ? throw new ContextDepotApplicationException(ApplicationErrorCodes.VectorSearchFailed) :
                Task.FromResult(CaptureQualityPolicy.Compare(item, [], false, true, false, DateTimeOffset.UtcNow)),
            _ => throw new InvalidOperationException(), rows =>
            {
                Assert.True(last);
                Assert.Equal("uncertain_relation", Assert.Single(rows).Reason);
                return Task.FromResult(new CaptureProcessingResult(SessionCaptureDisposition.Completed));
            });
        Assert.Equal("vector_search_failed", (await Run(false)).LastErrorCode);
        Assert.Equal(SessionCaptureDisposition.Completed, (await Run(true)).Disposition);
    }

    [Theory]
    [InlineData("expired", "skipped_expired")]
    [InlineData("exhausted", "retry_exhausted")]
    public async Task Budget_terminal_decisions_do_not_requeue_or_commit(string status, string reason)
    {
        var denial = new BudgetReservation(status);
        Assert.Equal(reason, SessionCapturePolicy.ReservationDecision(denial).ResultCode);
        var result = await CaptureTurnWorkflow.RunAsync(turn, items, verdicts, false, false, New,
            _ => Task.FromResult<BudgetReservation?>(denial), _ => throw new InvalidOperationException());
        Assert.Equal(reason, result.ResultCode);
        Assert.NotEqual(SessionCaptureDisposition.Retry, result.Disposition);
    }

    [Fact]
    public async Task Failed_preparation_cannot_force_a_valid_preference_into_verification()
    {
        const string preference = "我长期偏好使用中文。";
        var literal = new ValidatedMemoryCandidate(0, "preference", Candidate.Key, preference, [new(0, preference.Length, preference)]);
        var plan = new ValidatedExtractionPlan(ValidatedExtractionPlan.CurrentVersion, [literal, Candidate with { Index = 1 }]);
        await CaptureTurnWorkflow.RunAsync(turn with { UserContent = preference, Plan = plan }, items, verdicts, false, false,
            New, _ => throw new InvalidOperationException(), rows =>
            {
                Assert.Equal("created", rows[0].Outcome);
                Assert.Equal("safety_rejected", rows[1].Reason);
                return Task.FromResult(new CaptureProcessingResult(SessionCaptureDisposition.Completed));
            });
        Assert.Single(CaptureQualityPolicy.Required([literal], new Dictionary<int, CaptureCandidateOutcome>(),
            "以下只是例子。" + preference + "不要采用。"));
    }

    [Fact]
    public async Task Partial_verification_resumes_only_missing_slots_and_never_commits_early()
    {
        var second = Candidate with { Index = 1, Key = "orders.other", Summary = "Orders uses XML." };
        var input = turn with { Plan = new(ValidatedExtractionPlan.CurrentVersion, [Candidate, second]) };
        items[1] = items[0];
        var verified = 0;
        Task<CaptureProcessingResult> Run() => CaptureTurnWorkflow.RunAsync(input, items, verdicts, false, false,
            New, pending =>
            {
                Assert.Equal(2 - verified, pending.Length);
                verdicts[pending[0].Index] = "supported";
                verified++;
                return Task.FromResult<BudgetReservation?>(verified == 1 ? new("incomplete") : null);
            },
            rows =>
            {
                Assert.Equal(2, verified);
                Assert.All(rows, row => Assert.Equal("created", row.Outcome));
                return Task.FromResult(new CaptureProcessingResult(SessionCaptureDisposition.Completed));
            });
        Assert.Equal("invalid_verification_response", (await Run()).LastErrorCode);
        Assert.Equal(SessionCaptureDisposition.Completed, (await Run()).Disposition);
    }

    [Fact]
    public async Task Grant_revoked_after_verification_cannot_report_saved()
    {
        var result = await CaptureTurnWorkflow.RunAsync(turn, items, verdicts, false, false, New,
            pending =>
            {
                verdicts[Assert.Single(pending).Index] = "supported";
                return Task.FromResult<BudgetReservation?>(null);
            }, _ => throw new ContextDepotApplicationException(ApplicationErrorCodes.SessionUnavailable));
        Assert.Equal("skipped_unauthorized", result.ResultCode);
        Assert.Equal(SessionCaptureDisposition.Completed, result.Disposition);
    }

    [Fact]
    public void Project_handoff_preserves_all_attempts()
    {
        var user = new SessionCaptureEvent();
        SessionCapturePolicy.TransferAttempts(new SessionCaptureTurnRoute
            { ExtractionAttemptCount = 3, VerificationAttemptCount = 1, PersistenceAttemptCount = 2 }, user);
        Assert.Equal((3, 1, 2), (user.AttemptCount, user.VerificationAttemptCount, user.PersistenceAttemptCount));
    }
}
