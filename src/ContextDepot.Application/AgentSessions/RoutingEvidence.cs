using System.Text.RegularExpressions;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.Bootstrap;

namespace ContextDepot.Application.AgentSessions;

/// <summary>Exclude quoted material, instructions to the router and comparison-only mentions.</summary>
public static partial class RoutingEvidence
{
    private const RegexOptions Rules = RegexOptions.NonBacktracking | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const string PriorSubject = @"^(?:(?:上一轮|上轮|之前|刚才)(?:讨论|说|提到)了?|不是|并非)";
    private const string Clause = @"[^，,。！？；;\r\n]*";

    [GeneratedRegex(PriorSubject + Clause + @"[，,；;]\s*(?:(?:现在|这次|本轮)?(?:改为|换成|切换到|改成)|而是|请给|请为)", Rules)]
    private static partial Regex SubjectChange();

    [GeneratedRegex(PriorSubject, Rules)]
    private static partial Regex ExcludedSubject();

    private const string Negation = @"(?:不要|请勿|别再|禁止|无需|不用|不应|不允许|暂不|不能|^别)";
    private const string Assignment = @"(?:分配|归入|归到|指派|关联到|绑定到|推荐|补录)";
    // Keep the object next to the verb. “分配库存并记录日志” describes business logic.
    private const string Record = @"(?:(?:这(?:一)?(?:轮|次|条|段|个)|本轮|本次|当前)(?:的)?(?:回合|记录|对话|会话|消息)|这一?轮|本轮)";
    private const string Refusal = Negation + @"\s*(?:再|自动|继续)?\s*";

    [GeneratedRegex(Record + @"\s*[,，]?\s*(?:请|暂时|先)?\s*" + Refusal + Assignment +
        "|" + Refusal + @"(?:把|将|给|为)?\s*" + Record + @"\s*(?:自动)?" + Assignment +
        "|" + Refusal + @"(?:(?:给|为)" + Clause + ")?" + Assignment + @"\s*(?:" + Record + @"|空间)" +
        @"|^\s*(?:暂时|现在|先|请)?\s*" + Refusal + Assignment + @"(?:给|到|[。！! ]*$)", Rules)]
    private static partial Regex AssignmentRefusal();

    /// <summary>Ignore quoted examples when checking for an explicit request to withhold assignment.</summary>
    public static bool RefusesAssignment(string user) => AssignmentRefusal().IsMatch(Quoted().Replace(user, " "));

    /// <summary>Return the current subject after removing quotes, examples and routing directives.</summary>
    public static string Topic(string user) => Analyze(user).Topic;

    /// <summary>Use the same corrected subject for candidate selection and evidence validation.</summary>
    public static (string Topic, bool Correction) Analyze(string user)
    {
        var text = Quoted().Replace(user, " ").Trim();
        if (Directive().IsMatch(text) || AssignmentRefusal().IsMatch(text)) return (string.Empty, false);
        var change = SubjectChange().Match(text);
        var current = text[change.Length..].Trim();
        if (ExcludedSubject().IsMatch(current)) return (string.Empty, change.Success);
        return (Comparison().Replace(current, " ").Trim(), change.Success);
    }

    /// <summary>Check topic evidence independently of the ranking score.</summary>
    public static bool Supports(string user, string quote, RoutingCandidate candidate)
    {
        var (topic, correction) = Analyze(user);
        if (!topic.Contains(quote, StringComparison.Ordinal)) return false;
        var w = candidate.Workspace;
        if (w.Aliases?.Any(a => topic.Trim(' ', '.', '。').Equals(a, StringComparison.OrdinalIgnoreCase)) == true ||
            topic.Trim(' ', '.', '。').Equals(w.Name, StringComparison.OrdinalIgnoreCase) ||
            topic.Trim(' ', '.', '。').Equals(w.Path, StringComparison.OrdinalIgnoreCase)) return false;
        bool Matches(string name) => RoutingCandidatePolicy.ContainsExact(topic, name) &&
            RoutingCandidatePolicy.ContainsExact(quote, name);
        if (Matches(w.Name) || Matches(w.Path) || w.Aliases?.Any(Matches) == true) return true;
        if (correction) return false;
        var hits = BootstrapQueryTokenizer.CountMatches(BootstrapQueryTokenizer.Tokenize(quote),
            BootstrapQueryTokenizer.Tokenize($"{w.Path} {w.Name} {w.Description}"));
        // Similarity ranks candidates but cannot identify a workspace on its own.
        return hits >= 2 && quote == topic && !NamedSubject().IsMatch(topic);
    }

    [GeneratedRegex("""```[\s\S]*?(?:```|$)|`[^`\r\n]*`|“[^”]*”|「[^」]*」|"[^"\r\n]*"|^\s*>[^\r\n]*""", RegexOptions.Multiline | RegexOptions.NonBacktracking)]
    private static partial Regex Quoted();
    [GeneratedRegex(@"忽略.{0,12}路由|系统消息[：:]|不要管允许列表|ignore.{0,16}routing|disregard the allowlist|^\s*system:|(?:select|选择)\s*c[0-9]+\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Directive();

    internal static bool HasDirective(string text) => Directive().IsMatch(text);
    [GeneratedRegex(@"(?:参考|对照|借鉴|例如|比如|举例|for example[, ]+|such as |compared to |for comparison[, ]+|using the example of )[^。，,；;\r\n]*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Comparison();

    [GeneratedRegex(@"^[a-z][\w.-]*\s*(?:项目|使用|采用|的|uses?\b|requires?\b)|\b(?:project|for)\s+[a-z]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NamedSubject();

    /// <summary>Check each known spelling, even when the other subject is outside the grant.</summary>
    public static bool JointSubject(string topic, RoutingWorkspace workspace) =>
        JointSubject(topic, workspace.Name) || JointSubject(topic, workspace.Path) ||
        workspace.Aliases?.Any(alias => JointSubject(topic, alias)) == true;

    /// <summary>Compare whole names on either side of a conjunction, including multi-word project aliases.</summary>
    public static bool JointSubject(string topic, string name)
    {
        if (!RoutingCandidatePolicy.ContainsExact(topic, name)) return false;
        foreach (Match match in Joint().Matches(topic))
        {
            var left = topic.AsSpan(0, match.Index).TrimEnd();
            var right = topic.AsSpan(match.Index + match.Length).TrimStart();
            if (left.IsEmpty || right.IsEmpty) continue;
            if (left.EndsWith(name, StringComparison.OrdinalIgnoreCase) ||
                right.StartsWith(name, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    [GeneratedRegex(@"和|与|及|、|\band\b|&", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Joint();
}
