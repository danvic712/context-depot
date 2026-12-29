using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.Bootstrap;

namespace ContextDepot.Application.AgentSessions;

public static class RoutingCandidatePolicy
{
    public const string Version = "workspace-router-v2";

    /// <summary>Bound the candidate union before requiring exact support for an inline project.</summary>
    public static RoutingCandidateSet Select(AuthorizedWorkspaceSnapshot scope, string user,
        IReadOnlyDictionary<Guid, double> similarities, bool semanticConfigured, bool semanticTruncated = false,
        bool inline = false)
    {
        var version = inline ? (semanticConfigured ? InlineProject.Version : InlineProject.LexicalVersion)
            : Version + (semanticConfigured ? "" : "-lexical-only");
        if (scope.Workspaces.Count > 512 || semanticTruncated)
            return new([], version, new("ambiguous", ResultCode: "workspace_ambiguous", ResolverVersion: version));
        var correction = !inline && RoutingEvidence.ChangesSubject(user);
        var project = inline ? InlineProject.Parse(user) : null;
        if (inline && project is null)
            return new([], version, InlineProject.Abstain(user, version));
        user = project?.Statement.Text ?? RoutingEvidence.Topic(user);
        if (string.IsNullOrWhiteSpace(user))
            return new([], version, new("no_match", ResultCode: "no_subject", ResolverVersion: version));
        bool Exact(string value) => project is null ? ContainsExact(user, value) :
            project.IsExact(value);
        var tokens = BootstrapQueryTokenizer.Tokenize(user);
        var candidates = scope.Workspaces.DistinctBy(w => w.Id).Select(w => new RoutingCandidate(w,
            Exact(w.Path), Exact(w.Name) || !inline && w.Aliases?.Any(Exact) == true,
            BootstrapQueryTokenizer.CountMatches(tokens, BootstrapQueryTokenizer.Tokenize($"{w.Name} {w.Path} {w.Description}")),
            similarities.GetValueOrDefault(w.Id)))
            .Where(c => c.HasSupport && (!correction || c.ExactPath || c.ExactName))
            .OrderByDescending(c => c.ExactPath).ThenByDescending(c => c.ExactName)
            .ThenByDescending(c => c.MetadataMatches).ThenByDescending(c => c.MaxSimilarity)
            .ThenBy(c => c.Workspace.Path, StringComparer.Ordinal).ThenBy(c => c.Workspace.Id).ToArray();
        if (candidates.Length > 12 || (inline || candidates.Any(c => c.Workspace.Aliases?.Any(Exact) == true)) && candidates.Count(c => c.ExactName || c.ExactPath) > 1)
            return new([], version, new("ambiguous", ResultCode: "workspace_ambiguous", ResolverVersion: version));
        if (inline && !candidates.Any(c => c.ExactName || c.ExactPath))
            return new([], version, new("no_match", ResolverVersion: version));
        return candidates.Length == 0
            ? new([], version, new("no_match", ResultCode: "no_match", ResolverVersion: version))
            : new(candidates, version);
    }

    private static bool IdentifierPart(char c) => char.IsAsciiLetterOrDigit(c) || c is '_' or '-';

    /// <summary>Match a complete project identifier, excluding fragments of slugs and paths.</summary>
    public static bool ContainsExact(string user, string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var han = value.Count(c => c is >= '\u3400' and <= '\u9fff');
        if (han == 1) return false;
        for (var start = 0; start <= user.Length - value.Length; start++)
        {
            if (!user.AsSpan(start, value.Length).Equals(value.AsSpan(), StringComparison.OrdinalIgnoreCase)) continue;
            if (IdentifierPart(value[0]) && start > 0 &&
                (IdentifierPart(user[start - 1]) || user[start - 1] is '/' or '.' or '\\')) continue;
            var end = start + value.Length;
            if (IdentifierPart(value[^1]) && end < user.Length &&
                (IdentifierPart(user[end]) || user[end] is '/' or '\\' ||
                 user[end] == '.' && end + 1 < user.Length && IdentifierPart(user[end + 1]))) continue;
            return true;
        }
        return false;
    }
}
