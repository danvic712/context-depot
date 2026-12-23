using static ContextDepot.Application.Tests.Evaluation.CaptureComparison;

namespace ContextDepot.Application.Tests.Evaluation;

public sealed class CaptureComparisonTests
{
    private static readonly Scope Group = new("synthetic", "auto", "zh", "existing");
    private static readonly Case Expected = new("turn", Group, new Dictionary<string, string> { ["a"] = "created" });
    private static readonly Observation Saved = new("turn", "committed",
        new Dictionary<string, Item> { ["a"] = new("created") });

    [Fact]
    public void Unknown_delivery_of_a_forbidden_turn_prevents_a_perfect_precision_claim()
    {
        var forbidden = new Case("forbidden", Group, new Dictionary<string, string>());
        var result = Assert.Single(Evaluate([Expected, forbidden], "baseline", [Saved]));
        Assert.Null(result.Precision);
        Assert.Equal(1, result.Recall);
        Assert.Equal(1, result.UnknownTurns);
    }

    [Fact]
    public void Retrieval_loss_after_confirmed_commit_does_not_change_creation_accuracy()
    {
        var result = Assert.Single(Evaluate([Expected], "baseline", [
            Saved with { Items = new Dictionary<string, Item> { ["a"] = new("created", "retrieval", SearchHit: false) } }
        ]));
        Assert.Equal(1, result.Precision);
        Assert.Equal(1, result.Recall);
        Assert.Equal(1, result.SearchMisses);
    }

    [Fact]
    public void Reject_impossible_measurements_instead_of_offsetting_errors()
    {
        var invalid = new[] {
            Saved with { Stage = "expired" }, Saved with { Admission = Delivery.Partial },
            Saved with { Stages = [new("review", "turn", 1)] },
            Saved with { Calls = -1 }, Saved with { WaitMs = -1 }, Saved with { Slots = -1 },
            Saved with { Stage = "typo" }, Saved with { Stages = [new("review", "slot", 1, -1)] },
            Saved with { Items = new Dictionary<string, Item> { ["a"] = new("created", ExtraCopies: -1) } },
            Saved with { Items = new Dictionary<string, Item> { ["a"] = new("cretaed") } }
        };
        foreach (var row in invalid)
            Assert.ThrowsAny<ArgumentException>(() => Evaluate([Expected], "baseline", [row]));
    }

    [Fact]
    public void Comparison_keeps_structural_keys_new_errors_and_unknowns_separate()
    {
        Case[] cases = [
            new("a/b", Group, new Dictionary<string, string> { ["c"] = "created" }),
            new("a", Group, new Dictionary<string, string> { ["b/c"] = "created", ["bad"] = "rejected" }),
            new("missing", Group, new Dictionary<string, string> { ["x"] = "created" })];
        var baseline = Assert.Single(Evaluate(cases, "baseline", [
            new("a/b", "committed", new Dictionary<string, Item> { ["c"] = new("created") }),
            new("a", "review", new Dictionary<string, Item> { ["b/c"] = new("rejected"), ["bad"] = new("skipped") })
        ]));
        var trial = Assert.Single(Evaluate(cases, "trial", [
            new("a/b", "committed", new Dictionary<string, Item> { ["c"] = new("created", ExtraCopies: 1) }),
            new("a", "committed", new Dictionary<string, Item> {
                ["b/c"] = new("created"), ["bad"] = new("created"), ["extra"] = new("reused") }),
            new("missing", "committed", new Dictionary<string, Item> { ["x"] = new("created") })
        ]));
        var (gains, regressions, unresolved) = Compare(baseline, trial).Writes;
        Assert.Equal([new ItemKey("a", "b/c")], gains);
        Assert.Equal([new ItemKey("a/b", "c"), new("a", "bad"), new("a", "extra")], regressions);
        Assert.Equal([new ItemKey("missing", "x")], unresolved);
    }

    [Fact]
    public void Manifest_separates_missing_delivery_from_waiting_and_expired_turns()
    {
        Case[] cases = [Expected, Expected with { Id = "missing" }, Expected with { Id = "late" },
            Expected with { Id = "waiting" }];
        var empty = new Dictionary<string, Item>();
        var report = Assert.Single(Evaluate(cases, "baseline", [
            Saved with { Admission = Delivery.Confirmed },
            new("late", "expired", empty, Admission: Delivery.Partial),
            new("waiting", "pending", empty, Admission: Delivery.Pending)]));
        Assert.Equal(new Stage("delivery", "turn", 1, 1, 1, 1), report.Funnel.First());
        Assert.Equal(1, report.Expired);
        Assert.Equal(1, report.UnknownTurns);
        Assert.Equal(1, report.PendingTurns);
        Assert.Equal(1, report.Pending);
        Assert.Equal(1, report.Unknown);
        Assert.Equal(0.25, report.Recall);
        Assert.Null(report.Precision);
        Assert.Throws<ArgumentException>(() => Evaluate([Expected], "invalid", [Saved with { Stage = "pending" }]));
    }

    [Fact]
    public void Retrieval_changes_are_independent_of_write_accuracy()
    {
        static Report Run(bool? hit) => Assert.Single(Evaluate([Expected], "search", [
            Saved with { Items = new Dictionary<string, Item> { ["a"] = new("created", SearchHit: hit) } }]));
        var key = new ItemKey("turn", "a");
        var hit = Run(true);
        var miss = Run(false);
        var lost = Compare(hit, miss);
        Assert.Empty(lost.Writes.Regressions);
        Assert.Equal([key], lost.Retrieval.Regressions);
        Assert.Equal([key], Compare(miss, hit).Retrieval.Gains);
        Assert.Equal([key], Compare(Run(null), hit).Retrieval.Unresolved);
    }
}
