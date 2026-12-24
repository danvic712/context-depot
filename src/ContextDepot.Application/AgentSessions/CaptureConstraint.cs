using System.Text.RegularExpressions;
using ContextDepot.Application.AgentSessions.Dtos;

namespace ContextDepot.Application.AgentSessions;

/// <summary>Full statements only. Keep the original unit until both the quote and the summary agree.</summary>
internal sealed partial record CaptureConstraint(string Subject, string Property, string Raw, string Unit, string? Previous = null)
{
    private const string Prefix = @"\A\s*([A-Za-z][A-Za-z0-9_-]*)\s*的?\s*";
    private const string End = @"\s*[。.]?\s*\z";

    [GeneratedRegex(Prefix + @"捕获事件保留(?:时间从\s*([1-9][0-9]*)\s*(小时|天)\s*改为)?\s*([1-9][0-9]*)\s*(小时|天)" + End)]
    private static partial Regex Duration();

    [GeneratedRegex(Prefix + @"捕获每轮最多提取(?:的知识从\s*([1-9][0-9]*)\s*(条)\s*改为)?\s*([1-9][0-9]*)\s*(条)(知识)?" + End)]
    private static partial Regex Limit();

    [GeneratedRegex(Prefix + @"(前端|后端)使用\s*(\.?[A-Za-z][A-Za-z0-9_-]*)\s+([0-9]+(?:\.[0-9]+)*)" + End)]
    private static partial Regex Stack();

    internal static CaptureConstraint? Parse(string text, bool change = false)
    {
        if (Stack().Match(text) is { Success: true } stack)
            return new(stack.Groups[1].Value, stack.Groups[2].Value, stack.Groups[3].Value, stack.Groups[4].Value);
        var match = Duration().Match(text);
        var duration = match.Success;
        if (!duration) match = Limit().Match(text);
        var g = match.Groups;
        if (!match.Success || (!change && g[2].Success) || (!duration && !g[2].Success && !g[6].Success)) return null;
        return new(g[1].Value, duration ? "retention" : "limit", g[4].Value, g[5].Value,
            g[2].Success ? g[2].Value + g[3].Value : null);
    }

    // A correction can establish the identity and direction of a timeout, never unit equivalence.
    [GeneratedRegex(Prefix + @"(生产环境|开发环境)\s*请求超时(?:为|从\s*([1-9][0-9]*)\s*(毫秒|秒)\s*改为)\s*([1-9][0-9]*)\s*(毫秒|秒)" + End)]
    private static partial Regex Timeout();

    internal static CaptureConstraint? Statement(string text)
    {
        var m = Timeout().Match(text);
        if (!m.Success) return Parse(text, true);
        var g = m.Groups;
        return new(g[1].Value, g[2].Value, g[5].Value, g[6].Value,
            g[3].Success ? g[3].Value + g[4].Value : null);
    }

    internal bool SameTarget(CaptureConstraint other) => Subject == other.Subject && Property == other.Property;

    // A summary may omit the old value, but cannot invent or reverse a transition.
    internal bool Supports(CaptureConstraint claim) =>
        SameTarget(claim) && Raw == claim.Raw && Unit == claim.Unit &&
        (claim.Previous == null || claim.Previous == Previous);

    internal static CaptureConstraint? Supported(ValidatedMemoryCandidate item) =>
        item.Evidence is [var quote] && Parse(quote.Text, true) is { } source &&
        Parse(item.Summary, true) is { } claim && source.Supports(claim) ? source : null;

    internal long? Value => Property is "retention" or "limit" && long.TryParse(Raw, out var n)
        && (Unit != "天" || n <= long.MaxValue / 24) ? n * (Unit == "天" ? 24 : 1) : null;
}
