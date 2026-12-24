using static ContextDepot.Application.Tests.Evaluation.CaptureComparison;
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
    [InlineData(false, true, "assistant,user", "wrong_instance")]
    [InlineData(true, false, "", "not_sent")]
    [InlineData(true, true, "", "unknown")]
    [InlineData(true, true, "assistant", "unpaired")]
    [InlineData(true, true, "assistant,user,user", "paired")]
    [InlineData(true, true, "user,assistant,assistant", "paired")]
    public void Q01_Host_manifest_and_confirmed_phases(bool sameInstance, bool sent, string receipts, string expected)
    {
        // Only the synthetic host manifest can establish whether a send took place.
        var phases = receipts.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(role =>
            SessionCaptureProtocol.Normalize(new(2, "codex", "fixture", "turn", null, "event-" + role,
                null, null, Mode: "message", Messages: [new(role, "fixture")], WorkspaceMode: "auto")));
        var confirmed = phases.DistinctBy(x => x.EventIds.Single())
            .GroupBy(x => (x.ClientSessionId, x.TurnId)).ToArray();
        var paired = confirmed.Count(g => g.Select(x => x.Messages.Single().Role).ToHashSet().SetEquals(["assistant", "user"]));
        var stage = !sameInstance ? "wrong_instance" : !sent ? "not_sent" : confirmed.Length == 0 ? "unknown" :
            paired == 0 ? "unpaired" : "paired";
        Assert.Equal(expected, stage);
        Assert.InRange(paired, 0, 1);
    }

    private sealed record Statement(string Id, string Kind, string Text, string Verdict, string Expected,
        string? Quote = null, string? Prior = null);

    [Fact]
    public async Task P11_Compare_the_same_manifest_with_isolated_capture_settings()
    {
        var group = new Scope("synthetic", "explicit", "zh", "existing");
        Statement[] samples = [
            new("short", "preference", "我偏好中文。", "supported", "created"),
            new("decision", "decision", "ContextDepot 今后统一使用中文。", "supported", "created"),
            new("quote", "fact", "ContextDepot 的界面统一使用中文。", "supported", "created",
                Quote: " ContextDepot 的界面统一使用中文"),
            new("independent", "fact", "ContextDepot 的界面统一使用中文。", "supported", "created",
                Prior: "ContextDepot 的索引每天自动重建。"),
            new("temporary", "preference", "这次用中文", "insufficient", "rejected")
        ];
        var manifest = samples.Select(s => new Case(s.Id, group,
            new Dictionary<string, string> { ["language"] = s.Expected })).ToArray();

        async Task<Report> Run(string trial, SessionCaptureOptions options)
        {
            var results = new List<Observation>();
            foreach (var sample in samples)
            {
                var observed = await ReplayStatementAsync(sample.Kind, sample.Text, sample.Verdict, options,
                    sample.Quote, sample.Prior);
                results.Add(observed.AsObservation(sample.Id, sample.Expected));
            }
            var report = Assert.Single(Evaluate(manifest, trial, results.ToArray()));
            output.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                Dataset = "p11-statements-v1", Model = "fixed", Cutoff = "after-commit",
                options.MaxCallsPerHour, options.EnableShortSummaries, options.EnableDecisionReview,
                options.EnableQuoteRecovery, options.EnableEvidenceIds, options.EnableIndependentAttributes,
                options.EnableVectorGapRecovery, options.EnableInlineProjectRouting, report
            }));
            return report;
        }

        var baseline = await Run("baseline", new());
        Assert.Equal(4, baseline.ExpectedCreates);
        Assert.Equal(0, baseline.CorrectCreates);
        Assert.Null(baseline.Precision);
        var trials = new[]
        {
            await Run("short", new() { EnableShortSummaries = true }),
            await Run("decision", new() { EnableDecisionReview = true }),
            await Run("quote", new() { EnableQuoteRecovery = true }),
            await Run("independent", new() { EnableIndependentAttributes = true })
        };
        var ranked = trials.Select(report =>
        {
            var comparison = Compare(baseline, report);
            var (gains, regressions, unresolved) = comparison.Writes;
            var recovered = report.Items.Count(i => i.Expected == "created" && !baseline.Items.Single(b => b.Id == i.Id).Correct
                && gains.Contains(i.Id));
            return new { report.Trial, report.Group, report.Turns, report.UnknownTurns, report.PendingTurns, report.Unknown, report.Pending,
                recovered, gains, regressions, unresolved, comparison.Retrieval };
        }).OrderByDescending(row => row.recovered).ToArray();
        output.WriteLine(System.Text.Json.JsonSerializer.Serialize(ranked));
        foreach (var row in ranked)
        {
            Assert.Equal([new ItemKey(row.Trial, "language")], row.gains);
            Assert.Equal(1, row.recovered);
            Assert.Empty(row.regressions);
        }
        foreach (var candidate in trials)
        {
            Assert.Equal(samples.Length, candidate.Funnel.Single(s => s.Name == "validation").Entered);
            Assert.Equal(candidate.Trial == "independent" ? 1 : 2, candidate.Funnel.Single(s => s.Name == "review").Passed);
            Assert.Equal(0.25, candidate.Recall);
            Assert.Equal(1, candidate.Precision);
        }
    }

    [Fact]
    public void P11_Keep_route_abstention_in_the_manifest_but_out_of_visible_bound_turns()
    {
        var scope = new Scope("synthetic", "auto", "zh", "existing");
        Case[] manifest = [
            new("route", scope, new Dictionary<string, string> { ["a"] = "created" }),
            new("empty", scope, new Dictionary<string, string> { ["a"] = "created" }),
            new("new", scope, new Dictionary<string, string> { ["a"] = "created", ["b"] = "reused" }),
            new("partial", scope, new Dictionary<string, string> { ["a"] = "reused", ["b"] = "rejected" })];

        static Observation Turn(string id, string stage, Dictionary<string, Item> items, int slots)
        {
            var bound = stage == "route" ? 0 : 1;
            var extracted = slots == 0 ? 0 : 1;
            var accepted = items.Values.Count(i => i.Action is "created" or "reused");
            return new(id, stage, items, slots, Admission: Delivery.Confirmed, Stages: [
                new("pair", "turn", 1),
                new("route", "turn", bound, 1 - bound),
                new("extract", "turn", extracted, bound - extracted),
                new("decision", "slot", accepted, slots - accepted),
                new("commit", "transaction", extracted)
            ]);
        }

        var report = Assert.Single(Evaluate(manifest, "synthetic-funnel", [
            Turn("route", "route", new() { ["a"] = new("skipped", "route") }, 0),
            Turn("empty", "empty", new() { ["a"] = new("empty", "extraction") }, 0),
            Turn("new", "committed", new() { ["a"] = new("created"), ["b"] = new("reused") }, 2),
            Turn("partial", "committed", new() { ["a"] = new("reused"), ["b"] = new("rejected") }, 2)]));
        output.WriteLine(System.Text.Json.JsonSerializer.Serialize(report));
        Assert.Equal(4, report.Turns);
        Assert.Equal(4, report.Slots);
        Assert.Equal([4, 4, 3, 2, 3, 2], report.Funnel.Select(s => s.Passed));
        Assert.Equal([4, 4, 4, 3, 4, 2], report.Funnel.Select(s => s.Entered));
        Assert.Equal(2, report.CorrectReuses);
        Assert.Equal(1d / 3, report.Recall);
    }

    [Fact]
    public void P11_Separate_unknown_delivery_duplicate_writes_wrong_targets_and_search_misses()
    {
        var scope = new Scope("synthetic", "auto", "zh", "existing");
        var expected = new Dictionary<string, string> { ["a"] = "created" };
        Case[] manifest = [
            new("missing", scope, expected),
            new("mixed", scope, new Dictionary<string, string> { ["a"] = "created", ["b"] = "reused" }),
            new("wrong", scope with { Language = "en" }, expected)];
        var reports = Evaluate(manifest, "baseline", [
            new("mixed", "committed", new Dictionary<string, Item>
            {
                ["a"] = new("created", SearchHit: false, ExtraCopies: 1),
                ["b"] = new("reused", "wrong_target")
            }, Slots: 2, Calls: 1),
            new("wrong", "committed", new Dictionary<string, Item> { ["a"] = new("created", WrongSpace: true) })]);
        Assert.Equal(2, reports.Length);
        var mixed = reports.Single(r => r.Group == scope);
        Assert.Equal(1, mixed.UnknownTurns);
        Assert.Equal(1, mixed.Unknown);
        Assert.Null(mixed.Calls);
        Assert.Null(mixed.Precision);
        Assert.Equal(0.5, mixed.Recall);
        Assert.Equal(1, mixed.Errors);
        Assert.Equal(1, mixed.WrongReuses);
        Assert.Equal(1, mixed.SearchMisses);
        var wrong = reports.Single(r => r.Group.Language == "en");
        Assert.Equal(1, wrong.WrongSpaces);
        Assert.Equal(0, wrong.Recall);
        Assert.Equal(0, wrong.Precision);
    }

    private sealed record StatementResult(CaptureCandidateOutcome Receipt, int Validated, string? Verdict, int Stored)
    {
        public Observation AsObservation(string id, string expected)
        {
            var verified = Verdict is null ? 0 : 1;
            var supported = Verdict == "supported" ? 1 : 0;
            var difference = Validated == 0 ? "validation" : supported == 0 ? "review" : "relation";
            return new(id, "committed", new Dictionary<string, Item>
            {
                ["language"] = new(Receipt.Outcome, Receipt.Outcome == expected ? null : difference, Reason: Receipt.Reason)
            }, Slots: 1, Calls: 0, WaitMs: 0, Admission: Delivery.NotApplicable,
                Evidence: "fixed-verdict-and-receipt", Stages: [
                new("validation", "slot", Validated, 1 - Validated),
                new("review", "slot", supported, verified - supported),
                new("commit", "transaction", 1)
            ]);
        }
    }

    private static async Task<StatementResult> ReplayStatementAsync(
        string kind, string text, string verdict, SessionCaptureOptions options,
        string? quote = null, string? prior = null)
    {
        var store = new CaptureReplayStore();
        var validator = new ExtractionPlanValidator(new HighConfidenceSecretDetector(), options);
        var plan = validator.Validate([new(kind, "ui.language", Summary: text, Quotes: [quote ?? text])], text);
        var turn = store.Turn() with { UserContent = text, Plan = plan };
        ContextItem[] history = prior is null ? [] : [
            new(Guid.NewGuid(), turn.WorkspaceId, ContextKind.Fact, "contextdepot.index", null, prior, DateTimeOffset.UnixEpoch)];
        var prepared = plan.Candidates.ToDictionary(x => x.Index, x => new PreparedCaptureContext(
            new ContextItem(Guid.NewGuid(), turn.WorkspaceId, Enum.Parse<ContextKind>(kind, true),
                x.Key, null, x.Summary, DateTimeOffset.UnixEpoch)));
        var verdicts = new Dictionary<int, string>();
        await CaptureTurnWorkflow.RunAsync(turn, prepared, verdicts, false, false,
            (candidate, _) => Task.FromResult(CaptureQualityPolicy.Compare(candidate, history, false, false, history.Length == 0,
                DateTimeOffset.UnixEpoch, independentAttributes: options.EnableIndependentAttributes)),
            pending =>
            {
                foreach (var item in pending) verdicts.Add(item.Index, verdict);
                return Task.FromResult<BudgetReservation?>(null);
            },
            rows => Task.FromResult(store.Commit(turn.UserEventId, prepared, rows)), empty: history.Length == 0,
            independentAttributes: options.EnableIndependentAttributes);
        if (store.Records.Count != 0)
        {
            Assert.Equal(text, Assert.Single(store.Records).Content);
            Assert.Single(verdicts);
        }
        var receipt = Assert.Single(store.Receipts[turn.UserEventId]);
        Assert.Equal(receipt.Outcome == "created", store.Records.Count == 1);
        return new(receipt, plan.Candidates.Count, verdicts.GetValueOrDefault(receipt.Index), store.Records.Count);
    }

    [Theory]
    [InlineData("preference", "我偏好中文。", "supported", true)]
    [InlineData("preference", "这次用中文", "insufficient", false)]
    [InlineData("preference", "I prefer Chinese.", "supported", true)]
    [InlineData("preference", "日本語が好き。", "supported", true)]
    [InlineData("decision", "ContextDepot 今后统一使用中文。", "supported", true)]
    [InlineData("decision", "考虑统一使用中文。", "supported", false)]
    [InlineData("decision", "ContextDepot 今后统一使用中文吗？", "supported", false)]
    [InlineData("fact", "之前的决定作废", "insufficient", false)]
    public async Task Q02_Q03_Compare_fixed_responses_through_commit(string kind, string text, string verdict, bool expected)
    {
        async Task<(int Stored, int Verified)> Replay(SessionCaptureOptions options)
        {
            var observed = await ReplayStatementAsync(kind, text, verdict, options);
            return (observed.Stored, observed.Verdict is null ? 0 : 1);
        }

        var baseline = await Replay(new());
        var shortOnly = await Replay(new() { EnableShortSummaries = true });
        var decisionOnly = await Replay(new() { EnableDecisionReview = true });
        var combined = await Replay(new() { EnableShortSummaries = true, EnableDecisionReview = true });
        Assert.Equal(expected ? 1 : 0, combined.Stored);
        Assert.Equal(kind == "decision" ? decisionOnly : shortOnly, combined);
        if (text is "我偏好中文。" or "ContextDepot 今后统一使用中文。")
        {
            Assert.Equal((0, 0), baseline);
            Assert.Equal(baseline, kind == "decision" ? shortOnly : decisionOnly);
        }
        output.WriteLine($"baseline={baseline} short={shortOnly} decision={decisionOnly} combined={combined}");
    }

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
