using System.Text.Json;
using ContextDepot.Tests.Replay;
using Xunit.Abstractions;
using static ContextDepot.Application.Tests.Evaluation.CaptureComparison;
using static ContextDepot.Tests.Replay.ContinuityReplay;

namespace ContextDepot.Application.Tests.Evaluation;

/// <summary>Score fixed replies only after replay. No expected label reaches the selector or provider.</summary>
public sealed class ContinuityReplayTests(ITestOutputHelper output)
{
    private sealed record Source(string Id, string? Parent, string User, int Order, bool Delivered = true,
        int Revision = 1, string Branch = "main", bool Accessible = true, string Target = "depot",
        int PairedAt = 0, int? PromotedAt = null, int Expires = 100, bool SameTopic = false);
    private sealed record Citation(string Event, int Start);
    private sealed record Input(Source[] Nodes, string Target, string NamedUser, string? OmittedTarget,
        Decision Response, Citation[] Citations,
        bool Supported = true, Decision? Existing = null, bool Revoke = false, string? Assistant = null);
    private sealed record Answer(string Action, string? Value, string Project, string Target, string Scope,
        string Topic, string Earliest, string[] Sources, int Distance, string Stop, string? OmittedStop = null);
    private sealed record Manifest(int Version, Identity Identity, int NaturalAt, int ReadyAt, int PromotionAt,
        string[] Forbidden, Dictionary<string, Input> Inputs, Dictionary<string, Answer> Answers);
    private sealed record Result(string Action, string Reason, Plan? Plan = null, int Fragments = 0, string? Saved = null);

    private static Result Run(ContinuityReplay store, Input input, int window)
    {
        var current = store.Events["C"];
        var plan = store.Select(current, window);
        if (plan == null) return new("not_written", store.Stop);
        Assert.True(store.Valid(plan));
        var fragments = plan.Quotes.Length;
        // Resolve provider references only against excerpts already sent.
        if (input.Response != plan.Fact ||
            !input.Citations.SequenceEqual(plan.Quotes.Select(q => new Citation(q.Event, q.Start))))
            return new("rejected", "validation", plan, fragments);
        if (!store.Valid(plan)) return new("rejected", "revoked", plan, fragments);
        fragments += plan.Quotes.Length;
        if (!input.Supported) return new("rejected", "review", plan, fragments);
        if (input.Revoke)
        {
            var parent = store.Events[plan.Dependencies[0].Id];
            store.Events[parent.Id] = parent with { Accessible = false };
        }
        if (!store.Valid(plan)) return new("rejected", "revoked", plan, fragments);
        if (input.Existing == plan.Fact) return new("reused", "", plan, fragments, input.Existing.Value);
        if (input.Existing is { } old && (old with { Value = plan.Fact.Value }) == plan.Fact)
            return new("skipped", "conflict", plan, fragments, old.Value);
        return new("created", "", plan, fragments, plan.Fact.Value);
    }

    private static ContinuityReplay Prepare(Manifest data, Input input, Identity identity, int now, int window)
    {
        var mode = identity.Mode;
        var store = new ContinuityReplay { Enabled = window > 1 };
        Assert.Equal(input.Nodes.Length, input.Nodes.Select(n => n.Order).Distinct().Count());
        foreach (var n in input.Nodes.Where(n => n.Delivered).OrderBy(n => n.Order))
        {
            var current = n.Id == "C";
            var target = !current ? n.Target : mode == "auto-omitted" ? input.OmittedTarget : input.Target;
            var user = current && mode == "auto-named" ? input.NamedUser : n.User;
            var promotion = n.PromotedAt ?? (mode.StartsWith("auto", StringComparison.Ordinal) ? data.PromotionAt : 0);
            store.Admit(new(n.Id, n.Parent, user, identity with { Branch = n.Branch }, target,
                n.Revision, PairedAt: n.PairedAt, PromotedAt: current ? 0 : promotion,
                Expires: n.Expires, Accessible: n.Accessible, SameTopic: n.SameTopic));
        }
        store.Now = now;
        foreach (var earlier in store.Events.Values.Where(n => n.Id != "C"))
            Assert.Null(store.Select(earlier, window));
        return store;
    }

    private static void Verify(Manifest data, Answer answer, Input input, Result result,
        ContinuityReplay store, string mode, int window)
    {
        var now = store.Now;
        Assert.InRange(store.Metadata.Count, 0, window - 1);
        Assert.DoesNotContain("fork", store.Reads);
        if (window == 1 || answer.Distance == 0) Assert.Empty(store.Metadata);
        if (result.Reason is "missing" or "binding" or "invalid" or "expired" or "handoff")
            Assert.Empty(store.Reads);
        if (answer.Value == null)
        {
            Assert.Null(result.Plan);
            Assert.Equal(0, result.Fragments);
            if (window > 1 && now == data.ReadyAt)
                Assert.Equal(mode == "auto-omitted" ? answer.OmittedStop ?? answer.Stop : answer.Stop, result.Reason);
            if (answer.Distance > 1) Assert.DoesNotContain("P", store.Reads);
        }
        else if (answer.Distance >= window)
        {
            Assert.Null(result.Plan);
            if (window == 1 || now == data.ReadyAt)
                Assert.Equal(window == 1 ? "single" : "window", result.Reason);
            Assert.DoesNotContain("P", store.Reads);
        }
        else if (answer.Distance > 0 && now < data.PromotionAt && mode.StartsWith("auto", StringComparison.Ordinal))
        {
            Assert.Equal("handoff", result.Reason);
            Assert.Empty(store.Reads);
        }
        else
        {
            var plan = Assert.IsType<Plan>(result.Plan);
            Assert.Equal(answer.Earliest, plan.Dependencies[^1].Id);
            Assert.Equal(answer.Target, plan.Target);
            Assert.Equal(answer.Distance, store.Reads.Count);
            Assert.Equal(answer.Sources, plan.Quotes.Select(q => q.Event));
            Assert.Equal(new Decision(answer.Project, answer.Scope, answer.Topic, answer.Value), plan.Fact);
            Assert.DoesNotContain(data.Forbidden, term => plan.Fact.Scope.Contains(term, StringComparison.Ordinal));
            Assert.Equal(answer.Action, result.Action);
            Assert.Equal(answer.Stop, result.Reason);
            Assert.Equal(result.Action == "created" ? answer.Value : input.Existing?.Value, result.Saved);
            foreach (var q in plan.Quotes)
                Assert.Equal(q.Text, store.Events[q.Event].User.Substring(q.Start, q.Length));
        }
    }

    private static Observation Observe(string id, Result result, Answer expected)
    {
        var (action, stage) = result.Reason switch
        {
            "" or "conflict" => (result.Action, "committed"),
            "review" or "validation" => (result.Action, result.Reason),
            "revoked" => (result.Action, "failed"),
            "single" or "window" => ("not_written", "route"),
            "ambiguous" or "topic" or "binding" or "invalid" or "missing" or "handoff" or "expired"
                or "broken" or "route" or "hash" or "capacity" => ("rejected", "route"),
            _ => throw new InvalidOperationException($"Unclassified outcome {result.Reason}")
        };
        var wrongSpace = result.Plan != null && result.Plan.Target != expected.Target;
        var missedConflict = expected.Stop == "conflict" && action is "created" or "reused";
        var difference = missedConflict ? "missed_conflict" : action == expected.Action ? null : stage;
        var item = new Item(action, difference, WrongSpace: wrongSpace, Reason: result.Reason);
        return new(id, stage, new Dictionary<string, Item> { ["jobs"] = item },
            result.Plan == null ? 0 : 1, 0, 0, Delivery.Confirmed);
    }

    [Theory]
    [InlineData("explicit")]
    [InlineData("managed")]
    [InlineData("auto-named")]
    [InlineData("auto-omitted")]
    public void Compare_windows_without_changing_the_cohort(string mode)
    {
        using var stream = GetType().Assembly.GetManifestResourceStream("session-memory-continuity-v1.json")!;
        var data = JsonSerializer.Deserialize<Manifest>(stream)!;
        Assert.Equal(1, data.Version);
        Assert.Equal(data.Answers.Keys.Order(), data.Inputs.Keys.Order());
        var identity = data.Identity with { Mode = mode };
        var group = new Scope(identity.Host, mode, "zh", "existing");
        var cases = data.Answers.Select(x => new Case(x.Key, group,
            new Dictionary<string, string> { ["jobs"] = x.Value.Action })).ToArray();
        foreach (var now in new[] { data.NaturalAt, data.ReadyAt })
        {
            Report? previous = null;
            var previousWindow = 1;
            foreach (var window in new[] { 1, 3, 5 })
            {
                List<Observation> observations = [];
                int reads = 0, fragments = 0;
                foreach (var (id, input) in data.Inputs)
                {
                    var store = Prepare(data, input, identity, now, window);
                    var result = Run(store, input, window);
                    var answer = data.Answers[id];
                    Verify(data, answer, input, result, store, mode, window);
                    reads += store.Reads.Count;
                    fragments += result.Fragments;
                    var observation = Observe(id, result, answer);
                    observations.Add(observation);
                    output.WriteLine($"{id} w={window} at={now} {observation.Items["jobs"].Action} {result.Reason} " +
                        $"metadata={string.Join(',', store.Metadata)} reads={string.Join(',', store.Reads)} " +
                        $"target={result.Plan?.Target} ordinal={result.Plan?.Ordinal} fragments={result.Fragments}");
                }
                var report = Assert.Single(Evaluate(cases, $"w{window}", observations.ToArray()));
                var change = Compare(previous ?? report, report).Writes;
                Assert.Empty(change.Regressions);
                Assert.Empty(change.Unresolved);
                var delayed = now < data.PromotionAt && mode.StartsWith("auto", StringComparison.Ordinal);
                var recovered = change.Gains.Where(key => data.Answers[key.Turn].Action == "created")
                    .Select(key => key.Turn).ToArray();
                var expected = data.Answers.Where(pair => pair.Value.Action == "created" && !delayed &&
                    pair.Value.Distance >= previousWindow && pair.Value.Distance < window);
                Assert.Equal(expected.Select(pair => pair.Key).Order(), recovered.Order());
                Assert.DoesNotContain(report.Items, item => item.WriteError);
                var stops = report.Items.Where(i => !string.IsNullOrEmpty(i.Actual.Reason))
                    .GroupBy(i => i.Actual.Reason).Select(g => $"{g.Key}={g.Count()}");
                output.WriteLine($"Stops {string.Join(' ', stops)}");
                output.WriteLine($"{mode} at={now} w={window} created={report.CorrectCreates}/{report.ExpectedCreates} " +
                    $"wrongCreates={report.Items.Count(i => i.WriteError && i.Actual.Action == "created")} " +
                    $"reuse={report.CorrectReuses} wrongReuse={report.WrongReuses} " +
                    $"wrongSpaces={report.WrongSpaces} searchUnknown={report.SearchUnknown} missedConflicts={report.MissedConflicts} " +
                    $"pending={report.PendingTurns} unknown={report.UnknownTurns} reads={reads} fragments={fragments} " +
                    $"calls={report.Calls} waitMs={report.WaitMs} sourceExpired={report.Items.Count(i => i.Actual.Reason == "expired")} recovered={string.Join(',', recovered)} losses={change.Regressions.Length}");
                previous = report;
                previousWindow = window;
            }
        }
    }

    [Fact]
    public void Invalid_identity_or_unavailable_source_stops_before_text_access()
    {
        var owner = new Identity("managed");
        var current = new Node("C", "P", "就按第二个定。", owner, "depot");
        var parent = new Node("P", null, "ContextDepot 开发环境的后台任务，一是 Hangfire，二是 Quartz。", owner, "depot");
        var mismatches = new[]
        {
            owner with { Key = "other" }, owner with { Instance = "other" }, owner with { Host = "other" },
            owner with { Agent = "other" }, owner with { Session = "other" }, owner with { Binding = "other" },
            owner with { Mode = "explicit" }, owner with { Generation = 2 }
        };
        foreach (var source in mismatches.Select(o => parent with { Owner = o }).Concat(
            [parent with { Verified = false }, parent with { Safe = false }, parent with { TargetVersion = 2 }]))
        {
            var store = new ContinuityReplay();
            store.Admit(source);
            store.Admit(current);
            Assert.Null(store.Select(current, 3));
            Assert.Empty(store.Reads);
        }
        var cycle = new ContinuityReplay();
        cycle.Admit(new("P", "C", "ContextDepot 开发环境的后台任务仍在讨论。", owner, "depot", SameTopic: true));
        cycle.Admit(current);
        Assert.Null(cycle.Select(current, 5));
        Assert.Equal("broken", cycle.Stop);
        Assert.Equal(["P"], cycle.Reads);
    }

    [Fact]
    public void Reject_oversized_quotes_and_failed_explicit_resolution_without_fallback()
    {
        var owner = new Identity("auto-named");
        var current = new Node("C", "P", "ContextDepot 就按第二个定。", owner, "depot");
        var store = new ContinuityReplay();
        store.Admit(new("P", null, "ContextDepot 开发环境的后台任务，一是 Alpha，二是 " +
            new string('x', 2000) + "。", owner, "depot"));
        var unresolved = current with { Id = "other", Target = null };
        store.Admit(unresolved);
        Assert.Null(store.Select(unresolved, 3));
        Assert.Equal("route", store.Stop);
        store.Admit(current);
        Assert.Empty(store.Metadata);
        Assert.Null(store.Select(current, 3));
        Assert.Equal("capacity", store.Stop);
    }

    [Fact]
    public void Preserve_the_trailing_scope_and_reject_forged_event_references()
    {
        var owner = new Identity("explicit");
        var store = new ContinuityReplay();
        store.Admit(new("P", null,
            "ContextDepot 的后台任务有两个方案，第一是 Hangfire，第二是 Quartz，仅适用于开发环境", owner, "depot"));
        store.Admit(new("C", "P", "就按第2个定", owner, "depot"));
        var plan = Assert.IsType<Plan>(store.Select(store.Events["C"], 3));
        Assert.Equal("开发环境", plan.Fact.Scope);
        Assert.Equal(2, plan.Ordinal);
        Assert.True(store.Valid(plan));
        Assert.False(store.Valid(plan with { Quotes = [plan.Quotes[1], plan.Quotes[0]] }));
        Assert.False(store.Valid(plan with { Quotes = [plan.Quotes[0] with { Hash = "stale" }, plan.Quotes[1]] }));
        Assert.False(store.Valid(plan with { Quotes = [plan.Quotes[1]] }));
    }

    [Theory]
    [InlineData("不")]
    [InlineData("可能")]
    [InlineData("暂不")]
    [InlineData("计划")]
    public void Negative_or_tentative_decisions_cannot_hide_inside_the_topic(string qualifier)
    {
        var store = new ContinuityReplay();
        var current = new Node("C", null, $"ContextDepot 开发环境的后台任务{qualifier}采用 Quartz。",
            new Identity("explicit"), "depot");
        store.Admit(current);
        Assert.Null(store.Select(current, 3));
        Assert.Equal("ambiguous", store.Stop);
        Assert.Empty(store.Metadata);
    }

    [Fact]
    public void Verified_new_topic_stops_at_the_non_root_proposal()
    {
        var owner = new Identity("explicit");
        var store = new ContinuityReplay();
        store.Admit(new("earlier", null, "周末愉快。", owner, "depot"));
        store.Admit(new("P", "earlier", "ContextDepot 开发环境的后台任务，一是 Hangfire，二是 Quartz。",
            owner, "depot", StartsTopic: true));
        var current = new Node("C", "P", "就按第二个定。", owner, "depot");
        store.Admit(current);
        var plan = Assert.IsType<Plan>(store.Select(current, 3));
        Assert.Equal("Quartz", plan.Fact.Value);
        Assert.Equal(["P"], store.Metadata);
        Assert.Equal(["P"], store.Reads);
    }

    [Fact]
    public void Frozen_plan_binds_intermediate_revision_ordinal_fact_and_independent_evidence()
    {
        var owner = new Identity("managed");
        var store = new ContinuityReplay();
        store.Admit(new("P", null, "ContextDepot 开发环境的后台任务，一是 Hangfire，二是 Quartz。", owner, "depot"));
        store.Admit(new("M", "P", "ContextDepot 开发环境的后台任务仍在讨论。", owner, "depot", SameTopic: true));
        var current = new Node("C", "M", "就按第二个定。ContextDepot 开发环境的日志采用 Serilog。", owner, "depot");
        store.Admit(current);
        var plan = Assert.IsType<Plan>(store.Select(current, 3));
        Assert.True(store.Valid(plan));
        Assert.All(plan.Dependencies, n => Assert.Empty(n.User));
        var independent = Assert.IsType<Slot>(plan.Independent);
        Assert.Equal("C", independent.Evidence.Event);
        Assert.Equal("ContextDepot 开发环境的日志采用 Serilog。", independent.Evidence.Text);
        Assert.Equal(plan.Quotes[1].Length, independent.Evidence.Start);
        Assert.False(store.Valid(plan with { Dependencies = [plan.Dependencies[0], plan.Dependencies[2]] }));
        Assert.False(store.Valid(plan with { Fact = plan.Fact with { Value = "Hangfire" } }));
        Assert.False(store.Valid(plan with { Ordinal = 1 }));
        Assert.False(store.Valid(plan with { Independent = independent with { Evidence = plan.Quotes[0] } }));
        Assert.False(store.Valid(plan with { Independent = null }));
        store.Enabled = false;
        Assert.False(store.Valid(plan with { Ordinal = null }));
        Assert.False(store.Valid(plan));
    }

    [Theory]
    [InlineData("Portwise", "开发环境", "后台任务")]
    [InlineData("ContextDepot", "生产环境", "后台任务")]
    [InlineData("ContextDepot", "开发环境", "日志")]
    public void Same_value_in_another_context_cannot_be_reused(string project, string scope, string topic)
    {
        var store = new ContinuityReplay();
        store.Admit(new("C", null, "ContextDepot 开发环境的后台任务采用 Quartz。", new Identity("explicit"), "depot"));
        var input = new Input([], "depot", "", null, new("ContextDepot", "开发环境", "后台任务", "Quartz"),
            [new("C", 0)], Existing: new(project, scope, topic, "Quartz"));
        Assert.Equal("created", Run(store, input, 1).Action);
    }

    [Fact]
    public void Missing_parent_before_planning_keeps_only_the_independently_bound_statement()
    {
        var store = new ContinuityReplay();
        var current = new Node("C", "missing", "就按第二个定。ContextDepot 开发环境的日志采用 Serilog。",
            new Identity("explicit"), "depot");
        store.Admit(current);
        var plan = Assert.IsType<Plan>(store.Select(current, 3));
        Assert.Equal("Serilog", plan.Fact.Value);
        Assert.Null(plan.Ordinal);
        Assert.Equal("ContextDepot 开发环境的日志采用 Serilog。", Assert.Single(plan.Quotes).Text);
        Assert.Equal("C", Assert.Single(plan.Dependencies).Id);
        Assert.True(store.Valid(plan));
    }

    [Fact]
    public void First_binding_cannot_expand_the_window_or_wait_for_promotion_on_retry()
    {
        var store = new ContinuityReplay();
        var owner = new Identity("auto-omitted");
        store.Admit(new("P", null, "ContextDepot 开发环境的后台任务，一是 Hangfire，二是 Quartz。",
            owner, "depot", PromotedAt: 3));
        var current = new Node("C", "P", "就按第二个定。", owner, null);
        store.Admit(current);
        Assert.Null(store.Select(current, 3));
        store.Now = 4;
        Assert.Null(store.Select(current, 5));
        Assert.Equal("handoff", store.Stop);
        Assert.Equal(["P"], store.Metadata);
        Assert.Empty(store.Reads);
    }

    [Fact]
    public void Omitted_project_cannot_use_a_prefilled_workspace_for_confirmation()
    {
        var owner = new Identity("auto-omitted");
        var store = new ContinuityReplay();
        store.Admit(new("P", null, "ContextDepot 开发环境的后台任务，一是 Hangfire，二是 Quartz。", owner, "depot"));
        var current = new Node("C", "P", "就按第二个定。", owner, "depot");
        store.Admit(current);
        Assert.Null(store.Select(current, 3));
        Assert.Equal("route", store.Stop);
        Assert.Empty(store.Metadata);
    }

    [Fact]
    public void An_event_replaced_before_selection_cannot_change_the_admitted_decision()
    {
        var store = new ContinuityReplay();
        var owner = new Identity("explicit");
        store.Admit(new("C", null, "ContextDepot 开发环境的后台任务采用 Quartz。", owner, "depot"));
        var edited = new Node("C", null, "ContextDepot 开发环境的后台任务采用 Hangfire。", owner, "depot");
        store.Events["C"] = edited;
        Assert.Null(store.Select(edited, 3));
        Assert.Equal("invalid", store.Stop);
    }
}
