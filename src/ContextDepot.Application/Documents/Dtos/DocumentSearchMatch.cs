using ContextDepot.Application.Retrieval.Enums;
using System.Text.Json.Serialization;
using SearchMatchType = ContextDepot.Application.Retrieval.Enums.MatchType;

namespace ContextDepot.Application.Documents.Dtos;

/// <summary>A canonical Markdown excerpt match returned by explicit search.</summary>
/// <param name="DocumentId">The owning document identifier.</param>
/// <param name="Workspace">The owning workspace path.</param>
/// <param name="Path">The document path within the workspace.</param>
/// <param name="Title">The document title.</param>
/// <param name="HeadingPath">The matched section heading path.</param>
/// <param name="Excerpt">The matched excerpt content.</param>
/// <param name="MatchType">The retrieval mode that matched the excerpt.</param>
/// <param name="Ordinal">The one-based rank ordinal.</param>
public sealed record DocumentSearchMatch(
    Guid DocumentId,
    string Workspace,
    string Path,
    string Title,
    string HeadingPath,
    string Excerpt,
    SearchMatchType MatchType,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Ordinal = null)
{
    /// <summary>Internal signal for the authorized Web projection only.</summary>
    [JsonIgnore]
    public bool SemanticMatch { get; init; }

    /// <summary>The owning workspace identifier used for internal delivery attribution.</summary>
    [JsonIgnore]
    public Guid WorkspaceId { get; init; }

    /// <summary>The indexed document version observed alongside the returned excerpt.</summary>
    [JsonIgnore]
    public string? IndexedContentHash { get; init; }
}
