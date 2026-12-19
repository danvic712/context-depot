using System.Text.RegularExpressions;
using ContextDepot.Application.AgentSessions.Dtos;

namespace ContextDepot.Application.Retrieval;

/// <summary>Only complete, unqualified request timeout statements support unit conversion.</summary>
public sealed partial record RequestTimeout(string Subject, string Environment, long Milliseconds)
{
    [GeneratedRegex(@"\A\s*([a-zA-Z][a-zA-Z0-9_-]*)\s*(生产环境|开发环境)\s*请求超时为\s*([1-9][0-9]*)\s*(毫秒|秒)[。.]?\s*\z")]
    private static partial Regex Statement();

    [GeneratedRegex(@"\A\s*(?:[a-zA-Z0-9_-]+/)*([a-zA-Z][a-zA-Z0-9_-]*)\s*(生产环境|开发环境)\s*请求超时(?:是多少|为多少)?[？?]?\s*\z")]
    private static partial Regex Question();

    /// <summary>Recognize an explicit environment without interpreting other queries.</summary>
    public static RequestTimeout? Query(string query) => Question().Match(query) is { Success: true } m
        ? new(m.Groups[1].Value, m.Groups[2].Value, 0) : null;

    /// <summary>Only an explicit single scope can supply a missing service slug for an environment-only question.</summary>
    public static RequestTimeout? ScopedQuery(string query, string? path) =>
        Query(query) ?? (string.IsNullOrWhiteSpace(path) ? null : Query($"{path} {query}"));

    /// <summary>Use the same anchored grammar before SQL candidate truncation. Both fields come from Question.</summary>
    public string StatementPattern => $@"^\s*{Regex.Escape(Subject)}\s*{Environment}\s*请求超时为\s*[1-9][0-9]*\s*(毫秒|秒)[。.]?\s*$";

    /// <summary>Parse exactly one positive integer duration without rounding or overflow.</summary>
    public static RequestTimeout? Parse(string text)
    {
        var m = Statement().Match(text);
        if (!m.Success || !long.TryParse(m.Groups[3].Value, out var n)) return null;
        var factor = m.Groups[4].Value == "秒" ? 1000 : 1;
        return n <= long.MaxValue / factor ? new(m.Groups[1].Value, m.Groups[2].Value, n * factor) : null;
    }

    /// <summary>Require a single verbatim supporting sentence before expanding equality.</summary>
    public static RequestTimeout? Supported(ValidatedMemoryCandidate item) =>
        item.Evidence is [var quote] && quote.Text.Trim() == item.Summary.Trim() ? Parse(item.Summary) : null;
}
