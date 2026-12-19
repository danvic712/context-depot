using ContextDepot.Application.Bootstrap;
using ContextDepot.Domain.Contexts;
using ContextDepot.Domain.Documents;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;

namespace ContextDepot.Infrastructure.Repositories;

internal static class LexicalQueryExtensions
{
    public static IOrderedQueryable<ContextItem> OrderForQuery(
        this IQueryable<ContextItem> source, string query,
        ContextDepot.Application.Retrieval.RequestTimeout? requested = null)
    {
        var patterns = Prepare(query);
        if (patterns.Length == 0)
        {
            return source.OrderByDescending(context => context.Importance).ThenByDescending(context => context.UpdatedAt);
        }

        var target = requested ?? ContextDepot.Application.Retrieval.RequestTimeout.Query(query);
        var statement = target?.StatementPattern ?? "";
        var normalizedQuery = query.ToLowerInvariant();
        return source
            .Where(context => patterns.Any(pattern => Regex.IsMatch(
                    (context.Content + " " + (context.Title ?? "") + " " + (context.Key ?? "") +
                    " " + context.TagsJson + " " + context.MetadataJson).ToLower(), pattern)))
            .OrderByDescending(context => context.Key != null && normalizedQuery.Contains(context.Key.ToLower()))
            .ThenByDescending(context => statement != "" && Regex.IsMatch(context.Content, statement))
            .ThenByDescending(context => patterns.Count(pattern => Regex.IsMatch(
                (context.Content + " " + (context.Title ?? "") + " " + (context.Key ?? "") +
                " " + context.TagsJson + " " + context.MetadataJson).ToLower(), pattern)))
            .ThenByDescending(context => context.Importance)
            .ThenByDescending(context => context.UpdatedAt)
            .ThenBy(context => context.Id);
    }

    public static IOrderedQueryable<DocumentChunk> OrderForQuery(
        this IQueryable<DocumentChunk> source, string query)
    {
        var patterns = Prepare(query);
        if (patterns.Length == 0)
        {
            return source.OrderByDescending(chunk => chunk.UpdatedAt).ThenBy(chunk => chunk.DocumentId).ThenBy(chunk => chunk.Ordinal);
        }

        return source
            .Where(chunk => patterns.Any(pattern => Regex.IsMatch(
                    (chunk.Content + " " + chunk.Document!.Path + " " + chunk.Document.Title + " " + chunk.HeadingPath).ToLower(), pattern)))
            .OrderByDescending(chunk => patterns.Count(pattern => Regex.IsMatch(
                (chunk.Content + " " + chunk.Document!.Path + " " + chunk.Document.Title + " " + chunk.HeadingPath).ToLower(), pattern)))
            .ThenByDescending(chunk => chunk.UpdatedAt)
            .ThenBy(chunk => chunk.DocumentId)
            .ThenBy(chunk => chunk.Ordinal);
    }

    private static string[] Prepare(string query)
    {
        var tokens = BootstrapQueryTokenizer.Tokenize(query);
        var hasHanBigram = tokens.Any(token => token.Length == 2 && token[0] is >= '\u3400' and <= '\u9fff');
        // Tokens contain no regex metacharacters. Match complete ASCII tokens and
        // Han bigrams so substring false positives cannot exhaust candidate limits.
        var patterns = tokens.Where(token => !hasHanBigram || token.Length != 1 || token[0] is not (>= '\u3400' and <= '\u9fff'))
            .Select(token => token[0] is >= '\u3400' and <= '\u9fff'
                ? token : "(^|[^a-z0-9])" + token + "([^a-z0-9]|$)").ToArray();
        return patterns;
    }
}
