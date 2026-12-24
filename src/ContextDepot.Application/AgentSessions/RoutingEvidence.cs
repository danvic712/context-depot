using System.Text.RegularExpressions;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.Bootstrap;

namespace ContextDepot.Application.AgentSessions;

/// <summary>Exclude quoted material, instructions to the router and comparison-only mentions.</summary>
public static partial class RoutingEvidence
{
    /// <summary>Remove examples, quoted material and routing directives before workspace selection.</summary>
    public static string Topic(string user)
    {
        var text = Quoted().Replace(user, " ");
        return Directive().IsMatch(text) ? string.Empty : Comparison().Replace(text, " ").Trim();
    }

    /// <summary>Check topic evidence independently of the ranking score.</summary>
    public static bool Supports(string user, string quote, RoutingCandidate candidate)
    {
        var topic = Topic(user);
        if (!topic.Contains(quote, StringComparison.Ordinal)) return false;
        var w = candidate.Workspace;
        if (topic.Trim(' ', '.', '。').Equals(w.Name, StringComparison.OrdinalIgnoreCase) ||
            topic.Trim(' ', '.', '。').Equals(w.Path, StringComparison.OrdinalIgnoreCase)) return false;
        if (RoutingCandidatePolicy.ContainsExact(quote, w.Name) || RoutingCandidatePolicy.ContainsExact(quote, w.Path)) return true;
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

    /// <summary>Reject explicit joint subjects even when one is absent from the authorized pool.</summary>
    public static bool JointSubject(string topic, string name) =>
        Joint().Matches(topic).Any(m => m.Groups[1].Value.Equals(name, StringComparison.OrdinalIgnoreCase) ||
            m.Groups[2].Value.Equals(name, StringComparison.OrdinalIgnoreCase));

    [GeneratedRegex(@"([\w.-]+?)\s*(?:和|与|及|、|\band\b|&)\s*([\w.-]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Joint();
}
