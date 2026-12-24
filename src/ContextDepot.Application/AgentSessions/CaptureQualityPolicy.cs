using System.Text.RegularExpressions;
using ContextDepot.Application.AgentSessions.Contracts;
using ContextDepot.Application.AgentSessions.Enums;
using ContextDepot.Application.Retrieval;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.Bootstrap;
using ContextDepot.Domain.Contexts;

namespace ContextDepot.Application.AgentSessions;

/// <summary>Conservative comparison. Similarity identifies records to inspect, never permission to overwrite.</summary>
public static partial class CaptureQualityPolicy
{
    public const int Limit = 20;
    // Conservative candidate floor, independent of workspace selection. Never a reuse threshold.
    public const double SemanticThreshold = 0.75;

    private static string Normalize(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    private static string[] Values(string text) => Quantity().Matches(text).Select(x => x.Value.Replace(" ", "")).ToArray();

    // Only classify explicit, unambiguous environment markers. Other scopes require verification.
    private static string? EnvironmentOf(string text)
    {
        var production = Production().IsMatch(text);
        var development = Development().IsMatch(text);
        return production == development ? null : production ? "prod" : "dev";
    }

    private static bool SeparateScopes(string key, string text, string otherKey, string other) =>
        key != otherKey && EnvironmentOf(text) is { } left && EnvironmentOf(other) is { } right && left != right;

    /// <summary>Reject provable contradictions before any model verdict can override them.</summary>
    public static bool ContradictsEvidence(ValidatedMemoryCandidate item)
    {
        var text = string.Join(" ", item.Evidence.Select(x => x.Text));
        var original = Values(text);
        if (Values(item.Summary).Any(n => !original.Contains(n))) return true;

        var clauses = item.Evidence.SelectMany(x => Statements(x.Text)).ToArray();
        var claims = Statements(item.Summary);
        if (clauses.Length == 1 && claims.Length == 1)
            return ContradictsStatement(clauses[0], claims[0]);

        // Bind only uniquely attributable clauses. Keep the complete quotes for semantic review.
        foreach (var claim in claims)
        {
            var constraint = CaptureConstraint.Statement(claim);
            var scope = EnvironmentOf(claim);
            var property = AttributeOf(claim);
            var template = QuantityTemplate(claim);
            var matches = clauses.Where(c => constraint != null
                ? CaptureConstraint.Statement(c) is { } source && source.SameTarget(constraint)
                : ProjectRelation(claim, c, false) == CaptureRelation.Conflict ||
                    QuantityTemplate(c) == template || property != null && AttributeOf(c) == property &&
                    EnvironmentOf(c) == scope && !DifferentTargets(claim, c)).ToArray();
            if (matches is [var match] && ContradictsStatement(match, claim)) return true;
        }
        return false;
    }

    private static string QuantityTemplate(string text) => Normalize(Quantity().Replace(text, "#"));

    private static string[] Statements(string text) =>
        Clause().Split(text).Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();

    private static bool ContradictsStatement(string source, string claim)
    {
        if (CaptureConstraint.Statement(source) is { } original && CaptureConstraint.Statement(claim) is { } summary)
            return !original.Supports(summary);

        if (ProjectRelation(claim, source, false) == CaptureRelation.Conflict || DifferentTargets(claim, source))
            return true;
        var values = Values(source);
        var asserted = Values(claim);
        if (values.Length == 2 && ReversesChange(source, claim, values, asserted)) return true;
        return asserted.Any(n => !values.Contains(n)) ||
            (!Complex().IsMatch(source) && (values.Length == 1 && asserted.Length == 0 ||
                Negative().IsMatch(source) != Negative().IsMatch(claim)));
    }

    // A short correction can omit the service name. Only compare identical wording up to the change.
    private static bool ReversesChange(string source, string claim, string[] values, string[] asserted)
    {
        var template = QuantityTemplate(source);
        var change = ChangeSuffix().Match(template);
        if (!change.Success) return false;

        var statement = QuantityTemplate(claim);
        if (statement == template) return !values.SequenceEqual(asserted);
        var prefix = template[..change.Index].TrimEnd();
        return asserted is [var value] && value != values[1] &&
            (statement == prefix + " is #" || statement == prefix + "为#" || statement == prefix + "为 #");
    }

    [GeneratedRegex(@"(?:从\s*#\s*(?:改为|改成|调整为)\s*#|\bchanged from # to #)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ChangeSuffix();

    /// <summary>Do not offer an unrelated service or scope as the original target of a correction.</summary>
    internal static bool DifferentTargets(string summary, string history)
    {
        if (ProjectRelation(summary, history, true) == CaptureRelation.Occupied) return true;
        if (CaptureConstraint.Statement(summary) is { } current && CaptureConstraint.Statement(history) is { } previous)
            return !current.SameTarget(previous);
        if (EnvironmentOf(summary) is { } scope && EnvironmentOf(history) is { } oldScope && scope != oldScope)
            return true;
        if (AttributeOf(summary) is { } property && AttributeOf(history) is { } prior && property != prior)
            return true;
        var subject = ServiceName().Match(summary);
        var other = ServiceName().Match(history);
        return subject.Success && other.Success && subject.Groups[1].Value != other.Groups[1].Value;
    }

    // Parse entire single-property statements only. A compound statement remains a potential blocker.
    [GeneratedRegex(@"\A([A-Za-z][A-Za-z0-9_-]*)\s*的?\s*(?:界面(?:语言为|统一使用|统一用)(中文|英文)|索引(每天|每周|每月)自动重建)[。.]?\z")]
    private static partial Regex ProjectRule();

    private static bool Grounded(ValidatedMemoryCandidate item) =>
        item.Evidence is [var evidence] && evidence.Text.TrimEnd('。', '.') == item.Summary.TrimEnd('。', '.') &&
        ProjectRule().IsMatch(evidence.Text);

    private static CaptureRelation? ProjectRelation(string summary, string history, bool occupied)
    {
        var a = ProjectRule().Match(summary);
        var b = ProjectRule().Match(history);
        if (!a.Success || !b.Success || a.Groups[1].Value != b.Groups[1].Value) return null;
        if (a.Groups[2].Success != b.Groups[2].Success)
            return occupied ? CaptureRelation.Occupied : CaptureRelation.Independent;
        return a.Groups[2].Value != b.Groups[2].Value || a.Groups[3].Value != b.Groups[3].Value
            ? CaptureRelation.Conflict : null;
    }

    // Use explicit service labels only to rule out unsafe targets, never to authorize a write.
    [GeneratedRegex(@"\A\s*(?!(?:production|development|prod|dev|the|a|this|our)\b)([a-z][a-z0-9_-]*)(?:\s*的?\s*(?:生产环境|开发环境)|\s+(?:production|development|prod|dev|timeout|deployment|service)\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ServiceName();

    /// <summary>Only explicit, evidence-backed subject identifiers can rule out an unrelated namespace.</summary>
    public static string? Subject(ValidatedMemoryCandidate candidate)
    {
        var parts = candidate.Key.Split('.');
        if (parts.Length < 2 || parts[0].Length < 3 || parts[0] is "project" or "user" or "default") return null;
        return candidate.Evidence.Any(x => RoutingCandidatePolicy.ContainsExact(x.Text, parts[0])) &&
            RoutingCandidatePolicy.ContainsExact(candidate.Summary, parts[0]) ? parts[0] : null;
    }

    [GeneratedRegex(@"(?<timeout>超时|\btimeouts?\b)|(?<retry>重试|\bretr(?:y|ies)\b)|(?<deploy>部署|\bdeploy(?:ment)?s?\b)|(?<cache>缓存|\bcach(?:e|ing)\b)|(?<database>数据库|\bdatabases?\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Property();

    private static string? AttributeOf(string text)
    {
        var names = Property().Matches(text).SelectMany(m => m.Groups.Cast<Group>().Skip(1))
            .Where(g => g.Success).Select(g => g.Name).Distinct().ToArray();
        return names is [var name] ? name : null;
    }

    private static bool Independent(string key, string text, string otherKey, string other) =>
        SeparateScopes(key, text, otherKey, other) ||
        key != otherKey && AttributeOf(text) is { } left && AttributeOf(other) is { } right && left != right;

    private static bool DistinctSubjects(ValidatedMemoryCandidate a, ValidatedMemoryCandidate b) =>
        Subject(a) is { } left && Subject(b) is { } right && left != right &&
        !RoutingCandidatePolicy.ContainsExact(a.Summary, right) &&
        !RoutingCandidatePolicy.ContainsExact(b.Summary, left);

    private static bool Related(string key, string text, string otherKey, string other)
    {
        if (key == otherKey || Normalize(text) == Normalize(other)) return true;
        var left = BootstrapQueryTokenizer.Tokenize(text);
        var right = BootstrapQueryTokenizer.Tokenize(other);
        int hits = BootstrapQueryTokenizer.CountMatches(left, right);
        return hits >= 2 && (hits >= Math.Min(left.Count, right.Count) * .35 ||
            key.Split('.').Intersect(otherKey.Split('.')).Count() >= 2);
    }

    /// <summary>Check equivalence using the same relation as the final decision.</summary>
    public static bool Equivalent(ValidatedMemoryCandidate a, ValidatedMemoryCandidate b) =>
        Relation(a, b.Key, b.Summary, a.Kind == b.Kind, b) is CaptureRelation.Equal or CaptureRelation.Converted;

    // Compare new statements only with their supporting evidence. Stored text has already passed capture.
    private static CaptureRelation Relation(ValidatedMemoryCandidate a, string key, string text, bool sameKind,
        ValidatedMemoryCandidate? peer = null, bool independentAttributes = false)
    {
        if (independentAttributes && Grounded(a) && (peer is null || Grounded(peer)) &&
            ProjectRelation(a.Summary, text, a.Key == key) is { } relation) return relation;
        if (Normalize(a.Summary) == Normalize(text)) return sameKind ? CaptureRelation.Equal : CaptureRelation.Uncertain;
        bool occupied = a.Key == key;
        if (peer != null && DistinctSubjects(a, peer)) return occupied ? CaptureRelation.Occupied : CaptureRelation.Independent;
        if (occupied && DifferentTargets(a.Summary, text)) return CaptureRelation.Occupied;
        var left = CaptureConstraint.Supported(a);
        var right = peer == null ? CaptureConstraint.Parse(text) : CaptureConstraint.Supported(peer);
        if (left != null && right != null)
        {
            if (left.Subject != right.Subject || left.Property != right.Property)
                return occupied ? CaptureRelation.Occupied : CaptureRelation.Independent;
            if (left.Value is not { } value || right.Value is not { } other) return CaptureRelation.Uncertain;
            if (peer == null && left.Previous == right.Raw + right.Unit && value != other) return CaptureRelation.Supersedes;
            if (value != other) return CaptureRelation.Conflict;
            return sameKind && occupied && left.Previous == null && right.Previous == null ? CaptureRelation.Converted : CaptureRelation.Uncertain;
        }
        var timeout = RequestTimeout.Supported(a);
        var old = peer == null ? RequestTimeout.Parse(text) : RequestTimeout.Supported(peer);
        if (timeout != null && old != null)
        {
            if (timeout.Subject != old.Subject || timeout.Environment != old.Environment)
                return occupied ? CaptureRelation.Occupied : CaptureRelation.Independent;
            if (timeout.Milliseconds != old.Milliseconds) return CaptureRelation.Conflict;
            return sameKind && occupied ? CaptureRelation.Converted : CaptureRelation.Uncertain;
        }
        if (Independent(a.Key, a.Summary, key, text)) return CaptureRelation.Independent;
        if (occupied && (EnvironmentOf(a.Summary) != EnvironmentOf(text) || AttributeOf(a.Summary) != AttributeOf(text)))
            return CaptureRelation.Uncertain;
        var attribute = AttributeOf(a.Summary);
        bool shared = attribute != null && attribute == AttributeOf(text);
        if (!shared && !Related(a.Key, a.Summary, key, text))
            return peer == null ? CaptureRelation.Uncertain : CaptureRelation.Independent;
        if (EnvironmentOf(a.Summary) != EnvironmentOf(text)) return CaptureRelation.Uncertain;
        if (shared && Negative().IsMatch(a.Summary) != Negative().IsMatch(text)) return CaptureRelation.Conflict;
        if (shared && Values(text) is [var prior] && Values(a.Summary) is [var next] && prior != next)
        {
            if (peer == null && a.Evidence is [var quote] && Change().IsMatch(quote.Text) &&
                Values(quote.Text).SequenceEqual([prior, next]) && AttributeOf(quote.Text) == attribute &&
                EnvironmentOf(quote.Text) == EnvironmentOf(text) &&
                QuantityTemplate(a.Summary) == QuantityTemplate(text))
                return CaptureRelation.Supersedes;
            return CaptureRelation.Conflict;
        }
        if (peer == null && Complex().IsMatch(a.Summary) &&
            a.Summary.StartsWith(text.TrimEnd('。', '.'), StringComparison.Ordinal) &&
            Values(text).SequenceEqual(Values(a.Summary))) return CaptureRelation.Refinement;
        return CaptureRelation.Uncertain;
    }

    /// <summary>Evaluate every pair before choosing a representative. At most three slots participate.</summary>
    public static CaptureCandidateOutcome[] Decide(ValidatedExtractionPlan plan,
        IReadOnlyDictionary<int, PreparedCaptureContext> prepared, IReadOnlyDictionary<int, CaptureCandidateOutcome> proposed,
        IReadOnlyDictionary<int, string> verdicts, bool allowConversion = true, bool independentAttributes = false)
    {
        var outcomes = (plan.Rejected ?? []).ToDictionary(x => x.Index, x => new CaptureCandidateOutcome(x.Index, "rejected", Reason: x.Reason));
        var ready = new List<ValidatedMemoryCandidate>();
        var conflicts = new HashSet<int>();
        var uncertain = new HashSet<int>();
        foreach (var item in plan.Candidates.OrderBy(x => x.Index))
        {
            var i = item.Index;
            if (!prepared.ContainsKey(i)) outcomes[i] = new(i, "rejected", Reason: CaptureReason.SafetyRejected);
            // A resumed v2 plan can predate the current deterministic evidence checks.
            else if (ContradictsEvidence(item)) outcomes[i] = new(i, "rejected", Reason: CaptureReason.SemanticMismatch);
            else if (verdicts.GetValueOrDefault(i) is "supported" or "conflict")
            {
                ready.Add(item);
                if (verdicts[i] == "conflict") conflicts.Add(i);
            }
            else outcomes[i] = new(i, "rejected", Reason: verdicts.GetValueOrDefault(i) == "contradicted"
                ? CaptureReason.SemanticMismatch : CaptureReason.InsufficientSupport);
        }

        var edges = new List<(int Left, int Right)>();
        var converted = new HashSet<int>();
        foreach (var a in ready)
            foreach (var b in ready.Where(b => b.Index > a.Index))
            {
                var relation = Relation(a, b.Key, b.Summary, a.Kind == b.Kind, b, independentAttributes);
                if (relation == CaptureRelation.Independent) continue;
                if (relation is CaptureRelation.Equal or CaptureRelation.Converted)
                {
                    edges.Add((a.Index, b.Index));
                    if (relation == CaptureRelation.Converted) converted.UnionWith([a.Index, b.Index]);
                }
                else (relation == CaptureRelation.Conflict ? conflicts : uncertain).UnionWith([a.Index, b.Index]);
            }

        foreach (var item in ready)
        {
            var i = item.Index;
            if (outcomes.ContainsKey(i)) continue;
            var group = new HashSet<int> { i };
            // With three candidates, two passes cover even a non-transitive chain.
            for (int pass = 0; pass < 2; pass++)
                foreach (var edge in edges)
                    if (group.Contains(edge.Left) || group.Contains(edge.Right)) group.UnionWith([edge.Left, edge.Right]);

            var history = group.Select(index => proposed[index]).ToArray();
            var first = proposed[i];
            var blocked = group.Overlaps(conflicts) || group.Overlaps(uncertain) || group.Count == 3 && edges.Count != 3;
            string? reason = null;
            if (blocked) reason = group.Overlaps(conflicts) ? CaptureReason.Conflict : CaptureReason.UncertainRelation;
            else if (history.Any(x => x.Reason == CaptureReason.RecallIncomplete)) reason = CaptureReason.RecallIncomplete;
            else if (history.Any(x => x.Reason == CaptureReason.Conflict)) reason = CaptureReason.Conflict;
            else if (!allowConversion && group.Overlaps(converted) ||
                history.Any(x => x.Outcome != first.Outcome || x.ContextId != first.ContextId ||
                    x.Reason != first.Reason || x.Blocker != first.Blocker) ||
                group.Count > 1 && first.Outcome == "skipped" && first.Blocker == null)
            {
                reason = CaptureReason.UncertainRelation;
                blocked = group.Count > 1;
            }
            else if (first.Outcome == "skipped") reason = first.Reason;
            var target = first.Outcome == "created" ? prepared[i].Context.Id : first.ContextId;
            foreach (var index in group)
                outcomes[index] = reason != null ? new(index, "skipped", Reason: reason) { TurnBlocked = blocked } :
                    index == i ? first with { ContextId = target } : new(index, "reused", target, CaptureReason.SameTurn);
        }
        return outcomes.Values.OrderBy(x => x.Index).ToArray();
    }

    /// <summary>Collect only the historical rows responsible for this decision, without replaying recall.</summary>
    public static CaptureCandidateOutcome Compare(ValidatedMemoryCandidate item, IReadOnlyList<ContextItem> matches,
        bool truncated, bool degraded, bool empty, DateTimeOffset now, List<ContextItem>? blockers = null,
        bool independentAttributes = false, ICaptureMetrics? metrics = null)
    {
        CaptureCandidateOutcome Skip(string reason) => new(item.Index, "skipped", Reason: reason);
        // Count each signal at most once per candidate, including overlapping conditions.
        var independent = false;
        var occupied = false;
        var relevant = new List<(ContextItem Row, CaptureRelation Relation)>();
        foreach (var row in matches)
        {
            var relation = Relation(item, row.Key ?? "", row.Content,
                row.Kind.ToString().Equals(item.Kind, StringComparison.OrdinalIgnoreCase), independentAttributes: independentAttributes);
            if (relation == CaptureRelation.Independent) { independent = true; continue; }
            occupied |= relation == CaptureRelation.Occupied;
            if (row.ValidFrom > now || row.ValidUntil <= now || row.ExpiresAt <= now ||
                degraded && (relation == CaptureRelation.Converted || relation == CaptureRelation.Equal && row.Key != item.Key))
                relation = CaptureRelation.Uncertain;
            relevant.Add((row, relation));
        }
        if (independent) metrics?.Observe("recall", "independent");
        if (occupied) metrics?.Observe("recall", "occupied");
        if (truncated)
        {
            metrics?.Observe("recall", "truncated");
            return Skip(CaptureReason.RecallIncomplete);
        }
        if (relevant.Count == 0) return degraded && !empty ? Skip(CaptureReason.UncertainRelation) : new(item.Index, "created");
        if (relevant is [(_, CaptureRelation.Occupied)]) return Skip(CaptureReason.UncertainRelation);
        if (relevant is [var single] && single.Relation is CaptureRelation.Equal or CaptureRelation.Converted)
            return new(item.Index, "reused", single.Row.Id);
        if (relevant.Any(x => x.Relation == CaptureRelation.Conflict))
        {
            blockers?.AddRange(relevant.Where(x => x.Relation == CaptureRelation.Conflict).Select(x => x.Row));
            return Skip(CaptureReason.Conflict) with { Blocker = relevant.Count == 1 ? relevant[0].Row.Id : null };
        }
        if (relevant.Count != 1) return Skip(CaptureReason.UncertainRelation);
        var (target, relationToTarget) = relevant[0];
        blockers?.Add(target);
        var reason = relationToTarget switch
        {
            CaptureRelation.Supersedes => CaptureReason.Supersedes,
            CaptureRelation.Refinement => CaptureReason.Refinement,
            _ => CaptureReason.UncertainRelation
        };
        return Skip(reason) with { Blocker = target.Id };
    }

    [GeneratedRegex(@"生产(?:环境)?|\bprod(?:uction)?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Production();
    [GeneratedRegex(@"开发环境|开发(?=\s*\d)|\bdev(?:elopment)?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Development();
    [GeneratedRegex(@"[，,、；;。！？!?\r\n]|\.(?=\s|$)")]
    private static partial Regex Clause();
    [GeneratedRegex(@"[+-]?\d+(?:\.\d+)*(?: *(?:毫秒|秒|分钟|小时|天|%|ms\b|seconds?\b|minutes?\b|hours?\b|[smh]\b))?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Quantity();
    [GeneratedRegex(@"禁止|不允许|不得|不能|不再|不准|不使用|无需|不可|严禁|\b(?:no|never|not|without|forbid\w*|disabled|prohibited)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Negative();
    [GeneratedRegex(@"如果|除非|仅限|但|例外|改为|改成|[，,；;：:]|\b(?:if|only|unless|except|but|when|instead)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Complex();
    [GeneratedRegex(@"改为|改成|调整为|替换|\b(?:change[ds]?|replace[ds]?|instead)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Change();
}
