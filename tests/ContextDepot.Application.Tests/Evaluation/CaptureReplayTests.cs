using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.AgentSessions.Enums;
using ContextDepot.Application.Shared.Safety;
using ContextDepot.Domain.Contexts;
using ContextDepot.Domain.Contexts.Enums;
using Xunit.Abstractions;

namespace ContextDepot.Application.Tests.Evaluation;

/// <summary>Fixed provider responses. Diagnostic labels never participate in the write decision.</summary>
public sealed class CaptureReplayTests(ITestOutputHelper output)
{
    private static readonly ExtractionPlanValidator Validator = new(new HighConfidenceSecretDetector());

    [Theory]
    [InlineData(false, false, false, "undelivered", 0)]
    [InlineData(true, false, false, "empty_extraction", 0)]
    [InlineData(true, true, false, "missing_history", 1)]
    [InlineData(true, true, true, "reused", 0)]
    public async Task D03_Locate_first_divergence_and_count_extra_copies(bool delivered, bool extracted,
        bool recalled, string expected, int duplicates)
    {
        var store = new CaptureReplayStore();
        var old = store.NewFact();
        store.Records.Add(old);
        var turn = store.Turn();
        var result = delivered ? await ReplayAsync(store, turn, extracted, recalled) : null;
        var first = result == null ? "undelivered" : result.Length == 0 ? "empty_extraction" :
            !store.Hits.Contains(old.Id) ? "missing_history" : result.Single().Outcome;
        var copies = store.Records.Where(x => x.Content == old.Content && x.Id != old.Id).ToArray();
        Assert.Equal(expected, first);
        Assert.Equal(duplicates, copies.Length);
        Assert.Contains(old, store.Records);
        if (recalled) Assert.Equal(old.Id, Assert.Single(result!).ContextId);
        if (duplicates != 0) Assert.Equal(Assert.Single(copies).Id, Assert.Single(result!).ContextId);
        output.WriteLine($"first={first} copies={copies.Length} committedTurns={store.Receipts.Count}");
    }

    [Fact]
    public async Task D03_Replay_after_a_lost_response_preserves_the_original_receipt_and_record()
    {
        var store = new CaptureReplayStore();
        var turn = store.Turn();
        var created = Assert.Single(await ReplayAsync(store, turn, true, true));
        Assert.Equal("created", created.Outcome);
        Assert.Equal(Assert.Single(store.Records).Id, created.ContextId);

        // A second submission of the same event sees the committed receipt even if recall fails.
        var replayed = Assert.Single(await ReplayAsync(store, turn, true, false));
        Assert.Equal(created, replayed);
        Assert.Single(store.Receipts);
        Assert.Equal(created.ContextId, Assert.Single(store.Records).Id);

        // A distinct event with identical evidence must use comparison rather than receipt replay.
        var next = Assert.Single(await ReplayAsync(store, store.Turn(), true, true));
        Assert.Equal(("reused", created.ContextId), (next.Outcome, next.ContextId));
        Assert.Equal(2, store.Receipts.Count);
        Assert.Equal(created.ContextId, Assert.Single(store.Records).Id);
    }

    private static async Task<CaptureCandidateOutcome[]> ReplayAsync(CaptureReplayStore store, CapturedTurn turn,
        bool extracted, bool recalled, bool forceAbstention = false)
    {
        var text = turn.UserContent;
        var plan = Validator.Validate(extracted ? [new("fact", CaptureReplayStore.Key, Summary: text, Quotes: [text])] : [], text);
        var prepared = plan.Candidates.ToDictionary(x => x.Index, _ => new PreparedCaptureContext(store.NewFact()));
        var verdicts = new Dictionary<int, string>();
        var result = await CaptureTurnWorkflow.RunAsync(turn with { Plan = plan }, prepared, verdicts, true, false,
            (candidate, _) => Task.FromResult(CaptureQualityPolicy.Compare(candidate, store.Recall(recalled),
                forceAbstention, false, store.Records.Count == 0, DateTimeOffset.UnixEpoch)),
            pending =>
            {
                foreach (var candidate in pending) verdicts.Add(candidate.Index, "supported");
                return Task.FromResult<BudgetReservation?>(null);
            },
            outcomes => Task.FromResult(store.Commit(turn.UserEventId, prepared, outcomes)));
        Assert.Equal(SessionCaptureDisposition.Completed, result.Disposition);
        return store.Receipts[turn.UserEventId];
    }

    [Theory]
    [InlineData(5, 0)]
    [InlineData(1, 6)]
    public async Task E04_Compare_literal_preference_cost_at_fixed_arrival_times(int interval, int expectedPauses)
    {
        // A single FIFO consumer, independent empty workspaces, one key, no routing or embeddings.
        var options = new SessionCaptureOptions();
        async Task<(int Calls, int Waits, int Expired, int P95)> Run(bool baseline)
        {
            var sent = new Queue<int>();
            var latency = new List<int>();
            int minute = 0, calls = 0, waits = 0, expired = 0;
            for (var i = 0; i < 100; i++)
            {
                int arrival = i * interval;
                minute = Math.Max(minute, arrival);
                bool Send()
                {
                    while (sent.TryPeek(out var oldest) && oldest <= minute - 60) sent.Dequeue();
                    if (sent.Count >= options.MaxCallsPerHour)
                    {
                        minute = sent.Peek() + 60;
                        waits++;
                        while (sent.TryPeek(out var previous) && previous <= minute - 60) sent.Dequeue();
                    }
                    if (minute >= arrival + options.RetentionHours * 60) return false;
                    sent.Enqueue(minute);
                    calls++;
                    return true;
                }
                if (!Send()) { expired++; continue; }
                const string text = "我长期偏好使用中文。";
                var plan = Validator.Validate([new("preference", "user.language", Summary: text, Quotes: [text])], text);
                var turn = new CapturedTurn(Guid.NewGuid(), Guid.NewGuid(), Guid.Empty, Guid.NewGuid(),
                    DateTimeOffset.UnixEpoch.AddMinutes(minute + 1), text, "OK", Plan: plan);
                var prepared = new Dictionary<int, PreparedCaptureContext> { [0] = new(new ContextItem(Guid.NewGuid(),
                    Guid.Empty, ContextKind.Preference, "user.language", null, text, DateTimeOffset.UnixEpoch)) };
                var verdicts = new Dictionary<int, string>();
                if (baseline) verdicts.Add(0, "supported"); // Simulate only the former literal exemption.
                var result = await CaptureTurnWorkflow.RunAsync(turn, prepared, verdicts, false, false,
                    (item, _) => Task.FromResult(CaptureQualityPolicy.Compare(item, [], false, false, true, DateTimeOffset.UnixEpoch)),
                    pending =>
                    {
                        if (!Send()) return Task.FromResult<BudgetReservation?>(new("expired"));
                        verdicts.Add(Assert.Single(pending).Index, "supported");
                        return Task.FromResult<BudgetReservation?>(null);
                    }, rows =>
                    {
                        Assert.Equal("created", Assert.Single(rows).Outcome);
                        return Task.FromResult(new CaptureProcessingResult(SessionCaptureDisposition.Completed, "saved"));
                    }, empty: true);
                if (result.ResultCode == "skipped_expired") expired++;
                else latency.Add(minute - arrival);
                minute++;
            }
            latency.Sort();
            return (calls, waits, expired, latency[94]);
        }
        var before = await Run(true);
        var after = await Run(false);
        output.WriteLine($"interval={interval} (calls, pauses, expired, P95 minutes) baseline={before} candidate={after}");
        Assert.Equal(100, before.Calls);
        Assert.Equal(200, after.Calls);
        Assert.Equal(expectedPauses, after.Waits);
        Assert.Equal(0, before.Expired + after.Expired);
    }

    [Fact]
    public async Task D03_Forcing_all_eligible_candidates_to_skip_raises_false_abstention_and_lowers_recall()
    {
        static double? Rate(int count, int eligible) => eligible == 0 ? null : (double)count / eligible;
        static async Task<(double? FalseAbstention, double? Recall)> Measure(bool forceAbstention)
        {
            int eligible = 0, skipped = 0, correct = 0;
            foreach (var existing in new[] { false, true })
            {
                var store = new CaptureReplayStore();
                if (existing) store.Records.Add(store.NewFact());
                var outcome = Assert.Single(await ReplayAsync(store, store.Turn(), true, true, forceAbstention));
                eligible++;
                if (outcome.Outcome is "skipped" or "rejected") skipped++;
                if (outcome.Outcome == (existing ? "reused" : "created") &&
                    store.Records is [var row] && row.Id == outcome.ContextId) correct++;
            }
            return (Rate(skipped, eligible), Rate(correct, eligible));
        }

        var normal = await Measure(false);
        var forced = await Measure(true);
        Assert.Null(Rate(0, 0));
        Assert.Equal((0d, 1d), normal);
        Assert.Equal((1d, 0d), forced);
        output.WriteLine($"falseAbstention/recall normal={normal} forced={forced}");
    }
}
