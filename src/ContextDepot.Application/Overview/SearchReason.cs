using ContextDepot.Application.Bootstrap;
using ContextDepot.Application.Retrieval;

namespace ContextDepot.Application.Overview;

/// <summary>One verified search signal without hidden metadata or ranking scores.</summary>
/// <param name="Kind">The matching field or retrieval signal.</param>
/// <param name="Text">A short literal shared by the query and the visible content.</param>
public sealed record SearchReason(string Kind, string? Text = null)
{
    private const string EnvironmentKind = "environment";
    private const string KeyKind = "key";
    private const string TitleKind = "title";
    private const string DocumentPathKind = "document_path";
    private const string ContentKind = "content";
    private const string SemanticKind = "semantic";

    internal static IReadOnlyList<SearchReason>? Explain(string query, string? title, string content,
        string? key, string? path, bool semantic, string? scope = null)
    {
        var reasons = new List<SearchReason>();
        if (path is null && RequestTimeout.ScopedQuery(query, scope) is { } target &&
            RequestTimeout.Parse(content) is { } value && value.Subject == target.Subject &&
            value.Environment == target.Environment)
            reasons.Add(new(EnvironmentKind, target.Environment));
        bool Contains(string? field) => !string.IsNullOrWhiteSpace(field) &&
            query.Contains(field, StringComparison.OrdinalIgnoreCase);
        if (Contains(key)) reasons.Add(new(KeyKind));
        if (Contains(title)) reasons.Add(new(TitleKind));
        if (Contains(path)) reasons.Add(new(DocumentPathKind));
        var tokens = BootstrapQueryTokenizer.Tokenize(query);
        var visible = BootstrapQueryTokenizer.Tokenize(content);
        if (BootstrapQueryTokenizer.CountMatches(tokens, visible) > 0)
            reasons.Add(new(ContentKind, reasons.Any(reason => reason.Kind == EnvironmentKind) ? "请求超时" :
                tokens.Where(t => t.Length <= 32 && visible.Contains(t) && content.Contains(t) && query.Contains(t))
                    .OrderByDescending(t => t.Length).FirstOrDefault()));
        if (semantic) reasons.Add(new(SemanticKind));
        return reasons.Count == 0 ? null : reasons.Take(2).ToArray();
    }
}
