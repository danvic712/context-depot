using ContextDepot.Tests.Replay;
using static ContextDepot.Tests.Replay.ContinuityReplay;

namespace ContextDepot.Infrastructure.Tests.AgentSessions;

/// <summary>Offline transaction and retry boundaries. No database, clock, or provider dependency.</summary>
public sealed class ContinuityRecoveryTests
{
    private static readonly Identity Owner = new("auto-omitted");
    private static readonly Node Parent = new("P", null, "ContextDepot 开发环境的后台任务，一是 Hangfire，二是 Quartz。", Owner, "depot");
    private static readonly Node Current = new("C", "P", "就按第二个定。", Owner, null);

    // A single synthetic transaction journal survives worker restarts and lost acknowledgements.
    private sealed class Journal
    {
        internal ContinuityReplay Store { get; } = new();
        internal Dictionary<string, string> Outcomes { get; } = [];
        internal Dictionary<(string Key, string Event, int Slot), Decision> Knowledge { get; private set; } = [];
        internal int Sends { get; private set; }
        internal int Transactions { get; private set; }
        internal bool Paused { get; set; }
        internal bool Lease { get; set; } = true;
        internal bool AuditAccess { get; set; } = true;
        private Plan? _plan;
        private bool _reviewed;
        internal void Receive(Node node) => Store.Admit(node);

        internal string Resume(bool failTransaction = false, bool loseAck = false, Action? afterReview = null)
        {
            if (Outcomes.TryGetValue(Current.Id, out var previous)) return previous;
            if (!Lease || Paused) return "paused";
            if (_plan == null)
            {
                _plan = Store.Select(Store.Events[Current.Id], 3);
                if (_plan == null) return Finish(Store.Stop);
            }
            if (!Store.Valid(_plan)) return Finish("invalid");
            if (!_reviewed)
            {
                Sends++;
                _reviewed = true;
                afterReview?.Invoke();
            }
            if (!Lease || Paused) return "paused";
            if (!Store.Valid(_plan)) return Finish("invalid");
            var staged = new Dictionary<(string, string, int), Decision>(Knowledge);
            var current = _plan.Dependencies[^1];
            staged.Add((current.Owner.Key, current.Id, 0), _plan.Fact);
            if (_plan.Independent is { } slot) staged.Add((current.Owner.Key, current.Id, 1), slot.Fact);
            if (failTransaction) return "retry";
            Knowledge = staged;
            Transactions++;
            Finish("committed");
            return loseAck ? "unknown" : "committed";
        }

        internal Quote[] Audit() => AuditAccess && _plan != null && Store.Valid(_plan) ? _plan.Quotes : [];

        private string Finish(string status)
        {
            Outcomes.Add(Current.Id, status);
            if (status != "committed")
            {
                _plan = null;
                _reviewed = false;
            }
            return status;
        }
    }

    private static Journal Ready()
    {
        var journal = new Journal();
        journal.Receive(Parent);
        journal.Receive(Current);
        return journal;
    }

    [Fact]
    public void Missing_at_admission_and_unpromoted_at_first_binding_never_backfill()
    {
        var late = new Journal();
        late.Receive(Current);
        late.Receive(Parent);
        Assert.Equal("missing", late.Resume());
        Assert.Empty(late.Store.Reads);
        var pending = new Journal();
        pending.Receive(Parent with { PromotedAt = 2 });
        pending.Receive(Current);
        Assert.Equal("handoff", pending.Resume());
        pending.Store.Now = 2;
        pending.Receive(Current);
        Assert.Equal("handoff", pending.Resume());
        Assert.Empty(pending.Store.Reads);
        Assert.Equal(0, pending.Sends);
        Assert.Empty(pending.Knowledge);
        var promoted = new Journal();
        promoted.Receive(Parent with { PromotedAt = 2 });
        promoted.Receive(Current);
        promoted.Store.Now = 2;
        Assert.Equal("committed", promoted.Resume());
    }

    [Theory]
    [InlineData("cleanup")]
    [InlineData("revoked")]
    [InlineData("expired")]
    [InlineData("restart")]
    [InlineData("revision")]
    [InlineData("replaced")]
    public void Invalidation_before_send_after_review_and_on_retry_is_terminal(string cause)
    {
        foreach (var moment in new[] { "before", "review", "retry" })
        {
            var journal = Ready();
            var store = journal.Store;
            void Invalidate()
            {
                switch (cause)
                {
                    case "cleanup": store.Events.Remove("P"); break;
                    case "revoked": store.Events["P"] = Parent with { Accessible = false }; break;
                    case "expired": store.Now = Parent.Expires; break;
                    case "restart":
                        store.Enabled = false;
                        store.Enabled = true;
                        break;
                    case "revision": store.Events["P"] = Parent with { Revision = 2 }; break;
                    case "replaced": store.Events["P"] = Parent with { User = "changed" }; break;
                }
            }
            if (moment == "retry") Assert.Equal("retry", journal.Resume(failTransaction: true));
            if (moment != "review") Invalidate();
            var reason = journal.Resume(afterReview: moment == "review" ? Invalidate : null);
            Assert.Contains(reason, new[] { "missing", "invalid", "expired", "binding", "hash" });
            store.Events["P"] = Parent;
            Assert.Equal(reason, journal.Resume());
            Assert.Equal(moment == "before" ? 0 : 1, journal.Sends);
            Assert.Empty(journal.Audit());
            Assert.Empty(journal.Knowledge);
            Assert.Equal(0, journal.Transactions);
        }
    }

    [Fact]
    public void Lost_lease_pauses_and_retry_after_lost_ack_returns_original_result()
    {
        var journal = Ready();
        Assert.Equal("paused", journal.Resume(afterReview: () => journal.Lease = false));
        Assert.Empty(journal.Outcomes);
        journal.Lease = true;
        Assert.Equal("retry", journal.Resume(failTransaction: true));
        Assert.Empty(journal.Knowledge);
        Assert.Equal("unknown", journal.Resume(loseAck: true));
        journal.Receive(Current);
        Assert.Throws<InvalidOperationException>(() => journal.Receive(Current with { Parent = null }));
        Assert.Equal("committed", journal.Resume());
        Assert.Equal(1, journal.Sends);
        Assert.Equal(1, journal.Transactions);
        Assert.Equal("Quartz", Assert.Single(journal.Knowledge).Value.Value);
        Assert.Equal(new[] { "P", "C" }, journal.Audit().Select(q => q.Event));
        Assert.All(journal.Audit(), q => Assert.Equal(0, q.Start));
        journal.AuditAccess = false;
        Assert.Empty(journal.Audit());
        journal.AuditAccess = true;
        journal.Store.Events.Remove("P");
        Assert.Empty(journal.Audit());
        journal.Store.Enabled = false;
        Assert.Equal("committed", journal.Resume());
        Assert.Single(journal.Knowledge);
    }

    [Fact]
    public void Earliest_bridge_deadline_applies_during_pause_and_blocks_the_whole_plan()
    {
        var journal = new Journal();
        journal.Receive(Parent);
        journal.Receive(new("M", "P", "ContextDepot 开发环境的后台任务仍在讨论。", Owner, "depot", Expires: 2, SameTopic: true));
        journal.Receive(Current with { Parent = "M" });
        Assert.Equal("paused", journal.Resume(afterReview: () => journal.Paused = true));
        Assert.Equal(2, journal.Audit().Length);
        journal.Store.Now = 2;
        Assert.Empty(journal.Audit());
        journal.Paused = false;
        Assert.Equal("invalid", journal.Resume());
        Assert.Empty(journal.Knowledge);
        Assert.Equal(1, journal.Sends);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Mixed_plan_retries_both_slots_or_discards_both(bool revoke)
    {
        var journal = new Journal();
        var owner = new Identity("explicit");
        var parent = Parent with { Owner = owner };
        var current = new Node("C", "P", "就按第二个定。ContextDepot 开发环境的日志采用 Serilog。", owner, "depot");
        journal.Receive(parent);
        journal.Receive(current);
        Assert.Equal("retry", journal.Resume(failTransaction: true));
        Assert.Empty(journal.Knowledge);
        if (revoke) journal.Store.Events.Remove("P");
        Assert.Equal(revoke ? "invalid" : "committed", journal.Resume());
        Assert.Equal(revoke ? 0 : 1, journal.Transactions);
        Assert.Equal(1, journal.Sends);
        if (revoke) Assert.Empty(journal.Knowledge);
        else
        {
            Assert.Equal("Quartz", journal.Knowledge[(owner.Key, "C", 0)].Value);
            Assert.Equal("Serilog", journal.Knowledge[(owner.Key, "C", 1)].Value);
        }
    }

    [Fact]
    public void Disabled_admission_cannot_be_retroactively_linked()
    {
        var journal = new Journal();
        journal.Receive(Parent);
        journal.Store.Enabled = false;
        journal.Receive(Current);
        journal.Store.Enabled = true;
        Assert.Equal("invalid", journal.Resume());
        Assert.Empty(journal.Store.Metadata);
        Assert.Equal(0, journal.Sends);
    }

    [Theory]
    [InlineData("late", "missing")]
    [InlineData("unpaired", "invalid")]
    [InlineData("disabled", "invalid")]
    public void Later_confirmation_cannot_repair_an_ineligible_ancestor(string cause, string expected)
    {
        var journal = new Journal();
        if (cause == "disabled") journal.Store.Enabled = false;
        if (cause != "late") journal.Receive(Parent with { PairedAt = cause == "unpaired" ? 1 : 0 });
        journal.Store.Enabled = true;
        journal.Receive(new("M", "P", "ContextDepot 开发环境的后台任务仍在讨论。", Owner, "depot", SameTopic: true));
        if (cause == "late") journal.Receive(Parent);
        journal.Store.Now = 2;
        journal.Receive(Current with { Parent = "M" });
        Assert.Equal(expected, journal.Resume());
        Assert.Equal(["M"], journal.Store.Reads);
        Assert.Equal(0, journal.Sends);
        Assert.Empty(journal.Knowledge);
    }

    [Fact]
    public void Switching_off_and_on_invalidates_reviewed_plan_without_manual_epoch_changes()
    {
        var journal = Ready();
        Assert.Equal("retry", journal.Resume(failTransaction: true));
        journal.Store.Enabled = false;
        journal.Store.Enabled = true;
        Assert.Empty(journal.Audit());
        Assert.Equal("invalid", journal.Resume());
        Assert.Equal(1, journal.Sends);
        Assert.Empty(journal.Knowledge);
    }
}
