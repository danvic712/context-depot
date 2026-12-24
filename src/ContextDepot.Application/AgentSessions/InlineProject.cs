using System.Text.RegularExpressions;
using ContextDepot.Application.AgentSessions.Dtos;

namespace ContextDepot.Application.AgentSessions;

/// <summary>A single user-authored subject and the exact clause that must be quoted by the router.</summary>
public sealed partial record InlineProject(string Subject, EvidenceFragment Statement)
{
    public const string Version = "workspace-inline-v1";
    public const string LexicalVersion = Version + "-lexical-only";

    /// <summary>Both vector and lexical inline attempts prohibit project creation.</summary>
    public static bool IsInline(string? version) => version is Version or LexicalVersion;

    /// <summary>Keep a claimed strategy through retries, including when the experiment is disabled.</summary>
    public static string? Pin(string? version, string user, bool enabled, bool semantic) =>
        version ?? (enabled && user.Contains('`') ? semantic ? Version : LexicalVersion : null);

    // Restrict the trial to a complete declarative sentence. Never strip code delimiters globally.
    [GeneratedRegex(@"\A(?:(?:参考|对照|借鉴)\s*`[a-zA-Z][a-zA-Z0-9_-]*`\s*[,，]\s*(?<plain>[a-zA-Z][a-zA-Z0-9_-]*)|(?:(?:以后|今后|未来|项目|For|Project)\s*)?`(?<inline>[a-zA-Z][a-zA-Z0-9_-]*)`)(?<predicate>[^`。！？!?；;，,\r\n]+)[。.]*\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex StatementPattern();

    [GeneratedRegex(@"^\s*(?:项目\s*)?(?:的.{1,60}?(?:使用|采用|统一|为|设为|用|必须|禁止|允许|每天|每周|每月)|使用|采用|统一|必须|禁止|允许|需要|默认|今后|以后|支持|要求|\b(?:uses?|requires?|must|will|should|supports?)\b)\s*[\p{L}\p{N}]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Predicate();

    [GeneratedRegex(@"[a-zA-Z][a-zA-Z0-9_-]*\s*(?:和|与|及|、|&|\band\b)\s*[a-zA-Z]|(?:和|与|及|、|&|\band\b)\s*[a-zA-Z][a-zA-Z0-9_-]*\s*(?:的|项目|使用|采用)|(?:参考|例如|比如|对照|借鉴|相比|示例|命令|安装|路径|脚本|shell|npm |git |sudo |/|\\|[<>|$])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex UnsafeTail();

    /// <summary>Read the original UTF-16 range. Comparison-only mentions are never candidate subjects.</summary>
    public static InlineProject? Parse(string user)
    {
        var text = user.Trim();
        if (text.Length is < 2 or > 2000 || text.Contains('\n') || text.Contains('\r') ||
            RoutingEvidence.HasDirective(text) ||
            CaptureSentences.Split(text).Count != 1) return null;
        var match = StatementPattern().Match(text);
        if (!match.Success) return null;
        var tail = match.Groups["predicate"].Value;
        if (!Predicate().IsMatch(tail) || UnsafeTail().IsMatch(tail) ||
            OtherSubject().IsMatch(tail) || NonStatement().IsMatch(tail)) return null;
        var plain = match.Groups["plain"];
        var start = plain.Success ? plain.Index : 0;
        var subject = plain.Success ? plain.Value : match.Groups["inline"].Value;
        if (!subject.All(char.IsAscii)) return null;
        return new(subject,
            new(user.Length - user.TrimStart().Length + start, text.Length - start, text[start..]));
    }

    [GeneratedRegex("""["'“”‘’「」『』]|(?:吗|么|呢)[。.\s]*\z|是否|能否|可否|假设|假如|如果|示意|举例""", RegexOptions.NonBacktracking)]
    private static partial Regex NonStatement();

    // Check competing subjects before reducing the search to workspaces visible to this key.
    [GeneratedRegex(@"`?[a-zA-Z][a-zA-Z0-9_-]*`?\s*(?:和|与|及|、|&|\band\b)\s*`?[a-zA-Z]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Joint();

    [GeneratedRegex(@"`?[a-zA-Z][a-zA-Z0-9_-]*`?\s*(?:项目|的|也|则|使用|用|改用|采用|统一|必须|禁止|允许|需要|默认|支持|要求|\b(?:uses?|requires?|must|will|should|supports?)\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex OtherSubject();

    /// <summary>Distinguish concurrent subjects even when only one has a grant.</summary>
    public static RouteDecision Abstain(string user, string version)
    {
        var statement = StatementPattern().Match(user.Trim());
        var multiple = Joint().IsMatch(user) || (statement.Success
            ? OtherSubject().IsMatch(statement.Groups["predicate"].Value)
            : OtherSubject().Count(user) > 1);
        return new(multiple ? "ambiguous" : "no_match", ResolverVersion: version);
    }

    /// <summary>Refuse a retry when a pinned strategy is unavailable.</summary>
    public static bool CanResume(string? version, bool enabled, bool semantic, bool preparing = false) =>
        version is null or RoutingCandidatePolicy.Version or RoutingCandidatePolicy.Version + "-lexical-only" ||
        enabled && !preparing && version == (semantic ? Version : LexicalVersion);

    /// <summary>Require a full name or full path, never a path suffix or a similarity score.</summary>
    public bool IsExact(string value) => Subject.Equals(value, StringComparison.OrdinalIgnoreCase);

    /// <summary>Distinguish ambiguous scope from a missing or changed identity at commit time.</summary>
    public string? Rejection(RoutingWorkspace? chosen, AuthorizedWorkspaceSnapshot scope)
    {
        if (scope.Workspaces.Count > 512) return "workspace_ambiguous";
        var matches = scope.Workspaces.Where(w => IsExact(w.Name) || IsExact(w.Path))
            .DistinctBy(w => w.Id).Take(2).ToArray();
        if (matches.Length > 1) return "workspace_ambiguous";
        return chosen is not null && matches is [var current] && current.Id == chosen.Id &&
            current.Path == chosen.Path && current.Name == chosen.Name ? null : "workspace_no_match";
    }
}
