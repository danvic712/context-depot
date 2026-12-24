using System.Text.Json;
using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Tests.Replay;
using Xunit.Abstractions;
using static ContextDepot.Application.Tests.Evaluation.CaptureComparison;
using static ContextDepot.Tests.Replay.ContinuityReplay;

namespace ContextDepot.Application.Tests.Evaluation;

/// <summary>Q11 counterfactuals. Only the fixture supplies parent identities. No live protocol is assumed.</summary>
public sealed class DeliveryReplayTests(ITestOutputHelper output)
{
    private sealed record Scenario(string Id, string Turn, string? Busy = null, bool Correction = false,
        int Arrival = 0, int Pair = 1, int Claim = 2, int Resolve = 3, int Promote = 4, bool First = false,
        bool Revoked = false, bool Abstain = false, bool Unknown = false, Decision? Existing = null, int? Admission = null);
    private sealed record ExpectedItem(string Target, Decision Fact, string[] Sources);
    private sealed record Answer(string Ideal, Dictionary<string, string> Trials);
    private sealed record Fixture(int Version, int Binding, int QueuedBinding, string DelayCase, string[] Hosts,
        Dictionary<string, string> Texts, Scenario[] Inputs, Dictionary<string, ExpectedItem> ExpectedItems,
        Dictionary<string, Answer> Answers);
    private sealed record Trial(string Name, bool Deliver, bool Promote);
    private static readonly Trial[] Trials =
    [
        new("baseline", false, false), new("delivery", true, false),
        new("promotion", false, true), new("joint", true, true)
    ];

    private enum Parent { Independent, Missing, Late, Unpaired, Pending, Routing, Resolved, Abstained, Invalid, Ready, Unknown }
    private sealed record Result(Parent ParentState, string Reason, Plan? Written = null);

    // Order 0 and 2 denote commits immediately before and after binding at the same tick.
    private static int Position(int tick, int order = 1) => checked(3 * tick + order);

    private static Result Commit(ContinuityReplay store, Plan plan, Scenario input, Parent parent)
    {
        Assert.True(store.Valid(plan));
        var action = input.Existing == plan.Fact ? "reused" : "created";
        // A second delivery of exactly this confirmation must not produce another plan.
        var current = store.Events[input.Turn];
        store.Admit(current);
        Assert.Null(store.Select(current, 3));
        Assert.Equal("frozen", store.Stop);
        return new(parent, action, plan);
    }

    private Result Replay(Scenario input, Dictionary<string, string> texts, Identity owner, Trial trial, int binding)
    {
        var store = new ContinuityReplay();
        var lost = trial.Deliver ? null : input.Busy;
        if (input.Turn == "I")
        {
            if (lost == "I") return new(Parent.Independent, "not_sent");
            var independent = new Node("I", null, texts["I"], owner, "depot");
            store.Admit(independent);
            var fact = Assert.IsType<Plan>(store.Select(independent, 3));
            Assert.Empty(store.Metadata);
            return Commit(store, fact, input, Parent.Independent);
        }
        Assert.Equal("C", input.Turn);
        if (input.Unknown) return new(Parent.Unknown, "unknown");

        var parent = input.Correction ? "B" : "P";
        if (input.Correction) store.Admit(new("P", null, texts["P"], owner, "depot"));
        var schedule = new Schedule(input, binding, trial.Promote);
        var source = new Node(parent, input.Correction ? "P" : null, texts[parent], owner, "depot",
            PairedAt: Position(input.Pair), PromotedAt: schedule.Promotion ?? int.MaxValue);
        var delivered = lost != parent;
        var state = schedule.Status(delivered);
        if (delivered)
            output.WriteLine($"{owner.Host} {trial.Name} {input.Id} binding={binding} {schedule.Durations()}");

        void AdmitParent()
        {
            store.Now = Position(input.Arrival);
            store.Admit(source);
        }

        if (delivered && !schedule.Late) AdmitParent();
        store.Now = schedule.Admission;
        var confirmation = new Node("C", parent, texts["C"], owner, null);
        store.Admit(confirmation);
        if (delivered && schedule.Late && input.Arrival <= binding) AdmitParent();
        store.Now = Position(binding);
        if (state == Parent.Invalid) store.Events[parent] = source with { Accessible = false };
        var plan = store.Select(confirmation, 3);
        if (input.Correction) Assert.DoesNotContain("P", store.Metadata);
        if (plan != null)
        {
            Assert.Equal(Parent.Ready, state);
            return Commit(store, plan, input, state);
        }

        var reason = store.Stop;
        if (state != Parent.Ready) Assert.Empty(store.Reads);
        var lookups = store.Metadata.Count;
        if (delivered && input.Arrival > binding) AdmitParent();
        store.Now = Position(Math.Max(binding, input.Promote) + 1);
        Assert.Null(store.Select(confirmation, 3));
        Assert.Equal(lookups, store.Metadata.Count);
        Assert.Equal(reason, store.Stop);
        return new(state, (state, reason) switch
        {
            (Parent.Missing, "missing") => "missing",
            (Parent.Late, "missing") => "late",
            (Parent.Invalid, "invalid") => "revoked",
            (Parent.Unpaired, "invalid") => "unpaired",
            (Parent.Pending, "handoff") => "pending",
            (Parent.Routing, "handoff") => "routing",
            (Parent.Abstained, "handoff") => "abstain",
            (Parent.Resolved, "handoff") => "resolved",
            (Parent.Ready, "ambiguous") => "ambiguous",
            _ => throw new InvalidOperationException($"Unexpected binding result {state}/{reason}")
        });
    }

    private sealed class Schedule(Scenario input, int binding, bool accelerate)
    {
        internal int Admission => Position(input.Admission ?? binding);
        internal bool Late => Position(input.Arrival) > Admission;
        internal int? Promotion => input.Abstain ? null : accelerate
            ? Position(input.Resolve, 2) : Position(input.Promote, input.First ? 0 : 2);

        internal Parent Status(bool delivered)
        {
            if (!delivered) return Parent.Missing;
            if (Late) return Parent.Late;
            if (Position(input.Pair) > Admission) return Parent.Unpaired;
            if (input.Claim > binding) return Parent.Pending;
            if (input.Resolve > binding) return Parent.Routing;
            if (Promotion is null) return Parent.Abstained;
            if (Promotion > Position(binding)) return Parent.Resolved;
            return input.Revoked ? Parent.Invalid : Parent.Ready;
        }

        internal string Durations()
        {
            Assert.True(Admission <= Position(binding) && input.Arrival <= input.Pair &&
                input.Pair <= input.Claim && input.Claim <= input.Resolve && input.Resolve <= input.Promote);
            string Interval(int start, int end) => end <= Position(binding) ? (end / 3 - start).ToString() : "open";
            var handoff = Promotion is { } end ? Interval(input.Resolve, end) : "n/a";
            return $"pair-claim={Interval(input.Pair, Position(input.Claim))} " +
                $"claim-resolution={Interval(input.Claim, Position(input.Resolve))} resolution-promotion={handoff}";
        }
    }

    private static Observation Observe(string id, string reason)
    {
        if (reason == "unknown")
            return new(id, "unknown", new Dictionary<string, Item>(), Calls: 0, WaitMs: 0, Admission: Delivery.Unknown);
        var (action, stage) = reason switch
        {
            "created" or "reused" => (reason, "committed"),
            "not_sent" => ("not_written", "not_sent"),
            "missing" or "late" or "revoked" or "unpaired" or "pending" or "routing" or "abstain"
                or "resolved" or "ambiguous" => ("rejected", "route"),
            _ => throw new InvalidOperationException($"Unclassified Q11 outcome {reason}")
        };
        return new(id, stage, new Dictionary<string, Item> { ["decision"] = new(action, Reason: reason) },
            Calls: 0, WaitMs: 0, Admission: stage == "not_sent" ? Delivery.NotSent : Delivery.Confirmed);
    }

    private Report RunGroup(Fixture data, Scope group, Trial trial, Case[] cohort)
    {
        List<Observation> observations = [];
        List<Parent> states = [];
        foreach (var input in data.Inputs)
        {
            var result = Replay(input, data.Texts, new("auto-omitted", Host: group.Host, Session: input.Id), trial, data.Binding);
            if (result.Written is { } written)
            {
                var expected = data.ExpectedItems[input.Turn];
                Assert.Equal(expected.Target, written.Target);
                Assert.Equal(expected.Fact, written.Fact);
                Assert.Equal(expected.Sources, written.Quotes.Select(q => q.Event));
                Assert.Equal(input.Turn, written.Dependencies[^1].Id);
            }
            Assert.Equal(data.Answers[input.Id].Trials[trial.Name], result.Reason);
            states.Add(result.ParentState);
            observations.Add(Observe(input.Id, result.Reason));
            output.WriteLine($"{group.Host} {trial.Name} {input.Id} parent={result.ParentState} result={result.Reason}");
        }
        var report = Assert.Single(Evaluate(cohort, trial.Name, observations.ToArray()));
        Assert.Equal(0, report.Errors + report.WrongReuses + report.WrongSpaces);
        Assert.Equal(0, report.Calls);
        Assert.Equal(report.CorrectCreates + report.CorrectReuses, report.SearchUnknown);
        var parents = states.Where(s => s != Parent.Independent).ToArray();
        Assert.Equal(data.Inputs.Count(i => i.Turn == "C"), parents.Length);
        output.WriteLine($"{group.Host} {trial.Name} parents={parents.Length} " +
            string.Join(" ", parents.GroupBy(s => s).Select(g => $"{g.Key}={g.Count()}")));
        output.WriteLine($"{group.Host} {trial.Name} simulated={report.CorrectCreates}/{report.ExpectedCreates} " +
            $"reuse={report.CorrectReuses}/{report.ExpectedReuses} wrongReuse={report.WrongReuses} errors={report.Errors} " +
            $"unknown={report.UnknownTurns} searchUnknown={report.SearchUnknown} calls={report.Calls}");
        return report;
    }

    [Fact]
    public void Attribute_each_gain_once_and_keep_unobserved_receipts_unknown()
    {
        using var stream = GetType().Assembly.GetManifestResourceStream("session-memory-delivery-v1.json")!;
        var data = JsonSerializer.Deserialize<Fixture>(stream!, JsonSerializerOptions.Web)!;
        Assert.Equal(1, data.Version);
        Assert.Equal(data.Answers.Keys.Order(), data.Inputs.Select(s => s.Id).Order());
        Assert.All(data.Answers.Values, a => Assert.Equal(Trials.Select(t => t.Name).Order(), a.Trials.Keys.Order()));
        Assert.Equal(["pi", "thinkrail"], data.Hosts.Order());
        foreach (var host in data.Hosts)
        {
            var group = new Scope(host, "auto", "zh", "existing");
            var cohort = data.Answers.Select(pair => new Case(pair.Key, group,
                new Dictionary<string, string> { ["decision"] = pair.Value.Ideal })).ToArray();
            var reports = Trials.ToDictionary(t => t.Name, t => RunGroup(data, group, t, cohort));

            string[] Gains(string name)
            {
                var change = Compare(reports["baseline"], reports[name]).Writes;
                Assert.Empty(change.Regressions);
                Assert.Equal(data.Answers.Where(x => x.Value.Trials[name] == "unknown").Select(x => x.Key).Order(),
                    change.Unresolved.Select(k => k.Turn).Order());
                var actual = change.Gains.Select(k => k.Turn).Order().ToArray();
                Assert.Equal(data.Answers.Where(x => x.Value.Trials["baseline"] != x.Value.Ideal &&
                    x.Value.Trials[name] == x.Value.Ideal).Select(x => x.Key).Order(), actual);
                return actual;
            }
            var delivery = Gains("delivery");
            var promotion = Gains("promotion");
            var joint = Gains("joint");
            Assert.Empty(delivery.Union(promotion).Except(joint));
            Assert.Empty(delivery.Intersect(promotion));
            var independent = data.Inputs.Where(s => s.Turn == "I").Select(s => s.Id).ToHashSet();
            Assert.Contains(reports["baseline"].Items, item => independent.Contains(item.Id.Turn) && item.Clean);
            output.WriteLine($"{host} independent={string.Join(',', delivery.Where(independent.Contains))} " +
                $"parentDelivery={string.Join(',', delivery.Except(independent))} promotion={string.Join(',', promotion)} " +
                $"interaction={string.Join(',', joint.Except(delivery).Except(promotion))} losses=0");

            var delayed = data.Inputs.Single(s => s.Id == data.DelayCase);
            Assert.Equal("resolved", data.Answers[delayed.Id].Trials["baseline"]);
            var replay = Replay(delayed, data.Texts, new("auto-omitted", Host: host), Trials[0], data.QueuedBinding);
            Assert.Equal("created", replay.Reason);
            output.WriteLine($"{host} {delayed.Id} delayed-binding-only=1");
        }
    }

    [Fact]
    public void Parent_readiness_is_independent_of_content_and_admission()
    {
        var beforeAdmission = new Scenario("late", "C", Arrival: 3, Pair: 3, Claim: 3, Resolve: 4, Admission: 2);
        Assert.Equal(Parent.Late, new Schedule(beforeAdmission, 5, false).Status(true));
        Assert.Equal(Parent.Missing, new Schedule(beforeAdmission, 5, true).Status(false));
        var unpaired = beforeAdmission with { Arrival = 1 };
        Assert.Equal(Parent.Unpaired, new Schedule(unpaired, 5, false).Status(true));
        var withdrawn = new Scenario("withdrawn", "C", Correction: true);
        Assert.Equal(Parent.Ready, new Schedule(withdrawn, 5, false).Status(true));
        var abstained = new Schedule(withdrawn with { Abstain = true }, 5, false);
        Assert.Equal(Parent.Abstained, abstained.Status(true));
        Assert.Contains("resolution-promotion=n/a", abstained.Durations());
        Assert.Throws<InvalidOperationException>(() => Observe("id", "misspelled"));
    }

    [Fact]
    public void Codex_two_phase_identity_is_scored_separately_from_extension_delivery()
    {
        NormalizedSessionCapture Phase(string turn, string role) => SessionCaptureProtocol.Normalize(
            new SessionCaptureRequest(2, "codex", "fixture", turn, null, $"{turn}-{role}", null, null,
                Mode: "message", Messages: [new(role, "synthetic")], WorkspaceMode: "auto"));
        var messages = new[] { Phase("A", "assistant"), Phase("B", "user"), Phase("A", "user"), Phase("A", "user") };
        var groups = messages.DistinctBy(x => x.EventIds.Single()).GroupBy(x => (x.ClientSessionId, x.TurnId)).ToArray();
        Assert.Equal(2, groups.Length);
        Assert.Equal(["assistant", "user"], groups.Single(g => g.Key.TurnId == "A").Select(m => m.Messages.Single().Role));
        Assert.Single(groups.Single(g => g.Key.TurnId == "B"));
        output.WriteLine("codex paired=1 partial=1");
    }
}
