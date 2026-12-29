using System.Text.RegularExpressions;
using ContextDepot.Application.AgentSessions.Dtos;

namespace ContextDepot.Application.AgentSessions;

/// <summary>Route self-contained project preferences only. Never synthesize a fact from earlier text.</summary>
public static partial class WorkspaceContinuity
{
    private const RegexOptions Rules = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;

    [GeneratedRegex(@"^(?:(?:这个项目|本项目|该项目)(?:的)?(?:以后|今后|始终|统一|默认|必须|禁止|所有|界面|文档|测试|代码|提交|日志|页面|请求|超时)[\p{IsCJKUnifiedIdeographs}0-9 %]{1,80}|(?:this project|in this project,?) (?:always|must|should|uses?|requires?|defaults? to) [a-z0-9 %]{2,80})[。.！!]?$",Rules)]
    private static partial Regex Preference();

    [GeneratedRegex(@"(?:吗|是否|能否|能不能|可不可以|要不要|怎么|为何|哪里|上面|前述|那样|那个|这个方案|这一条|照旧|同上|之前|第[一二三四五六七八九十0-9]+个|改到|换到|也许|可能|例如|建议|切换|改为讨论|另一个|其他项目|其它项目|参考|比如|举例|上一轮|除非|如果|撤回|取消|刚才|前面|按第|方案|选项|\b(?:it|that|those|them|these|first one|second one|third one|above|before|same|earlier|maybe|perhaps|possibly|other|another|instead|switch|option|previous|example|except|if|not)\b)",Rules)]
    private static partial Regex Uncertain();

    [GeneratedRegex(@"^(?:上一轮(?:提到)?的?\s*(?<term>[a-z][a-z0-9_]{2,63})\s*属于\s*(?<name>[\p{L}0-9_. /+-]{2,80})|the previous turn about (?<term>[a-z][a-z0-9_]{2,63}) belongs to (?<name>[\p{L}0-9_. /+-]{2,80}))[。.]?$",Rules)]
    private static partial Regex Clarification();

    [GeneratedRegex(@"^[a-z][a-z0-9_]{2,63}\s*(?:的|以后|默认|必须|始终|禁止|统一|应当|需要|超时|must |always |requires |defaults to )[\p{L}0-9 %]{1,140}[。.]?$",Rules)]
    private static partial Regex Statement();

    private static IEnumerable<string> Names(RoutingWorkspace workspace) =>
        new[] { workspace.Name, workspace.Path }.Concat(workspace.Aliases ?? []);

    [GeneratedRegex(@"[a-z0-9_]+", Rules)]
    private static partial Regex Identifier();

    /// <summary>Check the user text for a conflicting project name before suggesting a directory pin.</summary>
    public static bool NamesProject(string text, RoutingWorkspace workspace) =>
        Names(workspace).Any(n => RoutingCandidatePolicy.ContainsExact(text, n));

    /// <summary>Explicit project subjects and non-self-contained confirmations remain outside inheritance.</summary>
    public static bool Inherits(string user, AuthorizedWorkspaceSnapshot scope)
    {
        var text = user.Trim();
        return scope.Workspaces.Count is > 0 and <= 512 && Preference().IsMatch(text) &&
            !Uncertain().IsMatch(text) && !RoutingEvidence.RefusesAssignment(text) &&
            !scope.Workspaces.SelectMany(Names).Any(n => RoutingCandidatePolicy.ContainsExact(text, n));
    }

    /// <summary>Require a literal previous-turn clarification and a unique pre-existing technical identifier.</summary>
    public static (Guid Target, string Term)? ClarifiedTarget(string user, AuthorizedWorkspaceSnapshot scope)
    {
        if (scope.Workspaces.Count is 0 or > 512) return null;
        var match = Clarification().Match(user.Trim().TrimEnd('。', '.'));
        if (!match.Success) return null;
        var name = match.Groups["name"].Value.Trim();
        var term = match.Groups["term"].Value;
        if (!term.Contains('_') || !term.Any(char.IsLetter)) return null;
        var named = scope.Workspaces.Where(w => Names(w).Contains(name, StringComparer.OrdinalIgnoreCase)).ToArray();
        var owners = scope.Workspaces.Where(w => Identifier().Matches(w.Description ?? "")
            .Any(m => m.Value.Equals(term, StringComparison.OrdinalIgnoreCase))).ToArray();
        return named.Length == 1 && owners.Length == 1 && named[0].Id == owners[0].Id ? (named[0].Id, term) : null;
    }

    /// <summary>The original statement must independently name the exact term and have one subject.</summary>
    public static bool SupportsRecovery(string original, string term, AuthorizedWorkspaceSnapshot scope)
    {
        var text = original.Trim();
        return Statement().IsMatch(text) && text.StartsWith(term, StringComparison.OrdinalIgnoreCase) &&
            text.Length > term.Length && !char.IsAsciiLetterOrDigit(text[term.Length]) && text[term.Length] != '_' &&
            !Uncertain().IsMatch(text) && !RoutingEvidence.RefusesAssignment(text) &&
            !scope.Workspaces.SelectMany(Names).Any(n => RoutingCandidatePolicy.ContainsExact(text, n));
    }

    /// <summary>Three manual assignments in at least two sessions, without conflicting destinations.</summary>
    public static Guid? Recommend(IReadOnlyList<(string Session, Guid Target)> samples) =>
        samples.Count >= 3 && samples.Any(x => x.Session != samples[0].Session) &&
        samples.All(x => x.Target == samples[0].Target) ? samples[0].Target : null;
}
