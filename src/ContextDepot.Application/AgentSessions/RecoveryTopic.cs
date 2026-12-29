using System.Text.RegularExpressions;
using ContextDepot.Application.AgentSessions.Dtos;

namespace ContextDepot.Application.AgentSessions;

/// <summary>Extract bounded subject phrases locally for the management confirmation sheet only.</summary>
public static partial class RecoveryTopic
{
    private const RegexOptions Rules = RegexOptions.NonBacktracking | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    [GeneratedRegex(@"(?:https?://|[/\\]|@|[{}<>]|\b[a-z0-9_-]{28,}\b|\d{7,})", Rules)]
    private static partial Regex PrivateMaterial();

    [GeneratedRegex(@"(?:[，。！？：；,;:!?\r\n]+|请帮我|帮我|这个项目|本项目|默认|统一使用|统一|必须|只在|需要|每页|采用|改为|设置为|按|的|\b(?:please|should|must|use|uses|requires|for|the|with|in|and|to)\b)", Rules)]
    private static partial Regex Breaks();

    [GeneratedRegex(@"^(修复|优化|调整|更新|实现|新增|删除|检查|完善|fix|update|add|remove|check)\s*([\p{L}0-9 _-]{2,24})$", Rules)]
    private static partial Regex ActionPrefix();

    /// <summary>Return no original message, quotes, assistant content or inferred target from permissions alone.</summary>
    public static (string? Topic, Guid? Suggested) Describe(string user, AuthorizedWorkspaceSnapshot scope,
        ExtractionPlanValidator safety)
    {
        if (!safety.SafeForPreview(user)) return default;
        var topic = RoutingEvidence.Topic(user).Trim().TrimEnd('.', '。', '!', '！', '?', '？');
        if (topic.Length < 2 || PrivateMaterial().IsMatch(topic)) return default;
        var terms = Breaks().Split(topic).Select(x => x.Trim(' ', '.', '-', '、'))
            .Where(x => x.Length is >= 2 and <= 24 && x.Length < topic.Length &&
                !x.EndsWith("示例", StringComparison.Ordinal) &&
                x.Any(char.IsLetter) && x.All(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_'))
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(3);
        var summary = string.Join(" · ", terms);
        if (summary.Length == 0)
        {
            var action = ActionPrefix().Match(topic);
            if (action.Success) summary = action.Groups[1].Value + " · " + action.Groups[2].Value;
        }
        var matches = scope.Workspaces.Where(w => WorkspaceContinuity.NamesProject(topic, w)).Take(2).ToArray();
        Guid? suggested = scope.Workspaces.Count <= 512 && matches is [var match] &&
            !RoutingEvidence.JointSubject(topic, match) && RoutingEvidence.Supports(topic, topic, new(match, true, true, 0, 0))
            ? match.Id : null;
        return (summary.Length == 0 ? null : summary, suggested);
    }
}
