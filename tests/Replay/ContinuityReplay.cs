using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ContextDepot.Tests.Replay;

/// <summary>Offline event store. Admission, first binding and recovery have separate validation boundaries.</summary>
internal sealed class ContinuityReplay
{
    internal record Identity(string Mode, string Host = "synthetic", string Session = "session",
        string Key = "key", string Agent = "agent", string Instance = "server", string Branch = "main",
        string Binding = "binding", int Generation = 1);

    internal record Node(string Id, string? Parent, string User, Identity Owner, string? Target,
        int Revision = 1, int ParentRevision = 1, int PairedAt = 0, int PromotedAt = 0, int Expires = 100,
        bool Accessible = true, bool Safe = true, bool Verified = true, int TargetVersion = 1, bool SameTopic = false,
        bool StartsTopic = false)
    {
        public string Digest { get; init; } = Hash(User);
        internal Node Metadata => this with { User = "" };
    }

    private sealed record Admission(Node Metadata, int? Epoch, string? ParentError);
    internal record Quote(string Event, string Hash, int Start, int Length, string Text);
    internal record Decision(string Project, string Scope, string Topic, string Value, string Kind = "decision");
    internal record Slot(Decision Fact, Quote Evidence);
    internal record Plan(string Target, Decision Fact, int? Ordinal, Node[] Dependencies, Quote[] Quotes,
        Slot? Independent = null)
    {
        internal int Deadline => Dependencies.Min(n => n.Expires);
    }

    // The fixture vocabulary is closed. A free-form topic could absorb "不" or "可能" before "采用".
    private const string Topic = "(?<topic>后台任务|日志)";
    private const string Scope = "(?<scope>开发环境|生产环境|测试环境)";
    private const string Subject = "(?<project>[A-Za-z]+) " + Scope + "的" + Topic;
    private const string Value = @"[A-Za-z][A-Za-z0-9.#+-]*";
    private static readonly Regex Standalone = Grammar(Subject + "采用 (?<value>" + Value + ")");
    private static readonly Regex Selection = Grammar("(?:(?<project>[A-Za-z]+) )?(?:就按第(?<rank>[一二三123])个定|确定用 (?<value>" + Value + "))");
    private static readonly Regex Proposal = Grammar(Subject + "，(?:一|1)是 (?<a>" + Value +
        ")，(?:二|2)是 (?<b>" + Value + ")(?:，(?:三|3)是 (?<c>" + Value + "))?");
    private static readonly Regex ScopedProposal = Grammar("(?<project>[A-Za-z]+) 的" + Topic +
        "有两个方案，第一是 (?<a>" + Value + ")，第二是 (?<b>" + Value + ")，仅适用于" + Scope);
    private static readonly Regex Bridge = Grammar(Subject + "仍在讨论");
    private static Regex Grammar(string pattern) => new(@"\A" + pattern + @"[。！!]?\z", RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    private readonly Dictionary<string, Admission> _admissions = [];
    private readonly Dictionary<string, string> _planDigests = [];
    private readonly Dictionary<string, string> _stops = [];
    private int _epoch;
    internal Dictionary<string, Node> Events { get; } = [];
    internal Dictionary<string, string> Workspaces { get; } = new() { ["ContextDepot"] = "depot", ["Portwise"] = "port" };
    internal List<string> Metadata { get; } = [];
    internal List<string> Reads { get; } = [];
    internal int Now { get; set; }
    internal bool Enabled
    {
        get;
        set
        {
            if (field && !value) _epoch++;
            field = value;
        }
    } = true;

    internal string Stop { get; private set; } = "";

    private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    private static Quote Cite(Node node, int start = 0, int? length = null) =>
        new(node.Id, node.Digest, start, length ?? node.User.Length - start, node.User.Substring(start, length ?? node.User.Length - start));
    private Plan? Reject(string reason)
    {
        Stop = reason;
        return null;
    }

    private bool Available(Node n) => n.Accessible && n.Safe && n.PairedAt <= Now && n.Expires > Now;
    private bool Eligible(Node n) => Enabled && n.Verified && Available(n) &&
        _admissions.TryGetValue(n.Id, out var admission) && admission.Epoch == _epoch && admission.Metadata == n.Metadata;

    /// <summary>Freeze every edge at arrival. A paired parent may still be waiting for promotion.</summary>
    internal void Admit(Node node)
    {
        if (_admissions.TryGetValue(node.Id, out var existing))
        {
            if (existing.Metadata != node.Metadata || node.Digest != Hash(node.User))
                throw new InvalidOperationException("Conflicting replay");
            return;
        }
        string? error = null;
        if (node.Parent is { } id)
        {
            if (!Events.TryGetValue(id, out var parent)) error = "missing";
            else if (parent.Expires <= Now) error = "expired";
            else if (!Eligible(parent)) error = "invalid";
        }
        var eligible = Enabled && node.Verified && node.Safe && node.Accessible && node.Expires > Now;
        _admissions.Add(node.Id, new(node.Metadata, eligible ? _epoch : null, error));
        Events.Add(node.Id, node);
    }

    /// <summary>Freeze the first decision and its sources. A retry must use the journaled plan.</summary>
    internal Plan? Select(Node current, int window)
    {
        if (window is not (1 or 3 or 5)) throw new ArgumentOutOfRangeException(nameof(window));
        if (_stops.TryGetValue(current.Id, out var stop)) return Reject(stop);
        if (_planDigests.ContainsKey(current.Id)) return Reject("frozen");
        Stop = "";
        var admitted = _admissions.TryGetValue(current.Id, out var admission) &&
            admission.Metadata == current.Metadata && Events.GetValueOrDefault(current.Id) == current;
        var plan = admitted && Available(current) && current.Digest == Hash(current.User)
            ? Classify(current, window) : Reject("invalid");
        if (plan != null)
        {
            var encoded = JsonSerializer.Serialize(plan);
            if (encoded.Length <= 32768)
            {
                _planDigests.Add(current.Id, Hash(encoded));
                return plan;
            }
            Stop = "capacity";
        }
        _stops.Add(current.Id, Stop);
        return null;
    }

    private Plan? Classify(Node current, int window)
    {
        var full = Standalone.Match(current.User.Trim());
        if (full.Success)
        {
            if (!Bound(full, current.Target)) return Reject("route");
            if (current.User.Length > 2000) return Reject("capacity");
            return new(current.Target!, Fact(full, full.Groups["value"].Value), null, [current.Metadata], [Cite(current)]);
        }

        var confirmation = Cite(current);
        Slot? independent = null;
        var split = current.User.IndexOf('。') + 1;
        if (current.Owner.Mode is "explicit" or "managed" && split > 0 && split < current.User.TrimEnd().Length)
        {
            var second = Standalone.Match(current.User[split..].Trim());
            if (!second.Success || !Bound(second, current.Target)) return Reject("ambiguous");
            if (current.User.Length - split > 2000) return Reject("capacity");
            independent = new(Fact(second, second.Groups["value"].Value), Cite(current, split));
            confirmation = Cite(current, 0, split);
        }
        var choice = Selection.Match(confirmation.Text.Trim());
        if (!choice.Success) return Reject("ambiguous");
        if (window == 1 || !Eligible(current))
            return IndependentOnly(current, independent, window == 1 ? "single" : "invalid");
        var named = choice.Groups["project"].Success;
        var validRoute = current.Owner.Mode switch
        {
            "auto-omitted" => !named && current.Target == null,
            "auto-named" => named && Bound(choice, current.Target),
            "explicit" or "managed" => current.Target != null && (!named || Bound(choice, current.Target)),
            _ => false
        };
        if (!validRoute) return Reject("route");
        return Resolve(current, window, choice, confirmation, independent) ??
            IndependentOnly(current, independent, Stop);
    }

    private Plan? IndependentOnly(Node current, Slot? slot, string reason)
    {
        if (slot == null) return Reject(reason);
        Stop = "";
        return new(current.Target!, slot.Fact, null, [current.Metadata], [slot.Evidence]);
    }

    private bool Bound(Match match, string? target) => target != null &&
        Workspaces.GetValueOrDefault(match.Groups["project"].Value) == target;

    private static Decision Fact(Match match, string value) =>
        new(match.Groups["project"].Value, match.Groups["scope"].Value, match.Groups["topic"].Value, value);

    private string? CheckParent(Node child, string id, string? target, out Node? parent)
    {
        parent = null;
        if (_admissions[child.Id].ParentError is { } error) return error;
        Metadata.Add(id);
        if (!Events.TryGetValue(id, out parent)) return "missing";
        if (parent.Owner != child.Owner || parent.Revision != child.ParentRevision ||
            parent.TargetVersion != child.TargetVersion || parent.Target is null ||
            target != null && parent.Target != target || !Workspaces.ContainsValue(parent.Target)) return "binding";
        if (Now >= parent.Expires) return "expired";
        if (!Eligible(parent)) return "invalid";
        return parent.PromotedAt > Now ? "handoff" : null;
    }

    private Plan? Resolve(Node current, int window, Match choice, Quote confirmation, Slot? independent)
    {
        List<Node> path = [current.Metadata];
        Decision? subject = null;
        var target = current.Target;
        while (path.Count < window)
        {
            var child = path[^1];
            if (child.Parent is not { } id || path.Any(n => n.Id == id)) return Reject("broken");
            if (CheckParent(child, id, target, out var parent) is { } reason) return Reject(reason);
            var node = parent!;
            target = node.Target;
            path.Add(node.Metadata);
            Reads.Add(id);
            if (Hash(node.User) != node.Digest) return Reject("hash");
            var source = node.User.Trim();
            var bridge = Bridge.Match(source);
            var match = bridge.Success ? bridge : Proposal.Match(source);
            if (!match.Success) match = ScopedProposal.Match(source);
            if (!match.Success) return Reject("ambiguous");
            var key = Fact(match, "");
            if (!Bound(match, target) || subject != null && key != subject) return Reject("topic");
            subject = key;
            if (bridge.Success)
            {
                if (!node.SameTopic) return Reject("topic");
                continue;
            }

            if (node.Parent != null && !node.StartsTopic) return Reject("ambiguous");
            var selected = Choose(match, choice, source);
            if (selected is not { } option || independent != null && (independent.Fact with { Value = "" }) == key)
                return Reject("ambiguous");
            if (node.User.Length + confirmation.Length > 2000) return Reject("capacity");
            path.Reverse();
            return new(target!, key with { Value = option.Value }, option.Ordinal,
                path.ToArray(), [Cite(node), confirmation], independent);
        }
        return Reject("window");
    }

    private static (string Value, int Ordinal)? Choose(Match match, Match choice, string source)
    {
        var options = new[] { "a", "b", "c" }.Select(k => match.Groups[k].Value).Where(v => v.Length > 0).ToArray();
        var rank = choice.Groups["rank"].Value;
        var index = rank.Length == 0 ? Array.IndexOf(options, choice.Groups["value"].Value)
            : "一二三123".IndexOf(rank[0]) % 3;
        if (index < 0 || index >= options.Length || options.Distinct(StringComparer.OrdinalIgnoreCase).Count() != options.Length)
            return null;
        var value = options[index];
        return source.IndexOf(value, StringComparison.Ordinal) == source.LastIndexOf(value, StringComparison.Ordinal)
            ? (value, index + 1) : null;
    }

    /// <summary>Compare against the independently retained plan digest before dereferencing any live source.</summary>
    internal bool Valid(Plan plan)
    {
        if (plan.Dependencies.Length == 0 ||
            _planDigests.GetValueOrDefault(plan.Dependencies[^1].Id) != Hash(JsonSerializer.Serialize(plan))) return false;
        if (Now >= plan.Deadline || !Workspaces.TryGetValue(plan.Fact.Project, out var target) || target != plan.Target ||
            plan.Independent is { } slot && Workspaces.GetValueOrDefault(slot.Fact.Project) != target) return false;
        foreach (var reference in plan.Dependencies)
        {
            if (!Events.TryGetValue(reference.Id, out var live) || live.Metadata != reference || !Available(live) ||
                plan.Dependencies.Length > 1 && !Eligible(live)) return false;
        }
        return plan.Dependencies.All(n => Hash(Events[n.Id].User) == n.Digest);
    }
}
