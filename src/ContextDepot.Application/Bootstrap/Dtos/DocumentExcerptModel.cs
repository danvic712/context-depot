using System.Text.Json.Serialization;

namespace ContextDepot.Application.Bootstrap.Dtos;

/// <summary>A document excerpt returned in a bootstrap context response.</summary>
/// <param name="DocumentId">The owning document identifier.</param>
/// <param name="ChunkId">The excerpt chunk identifier.</param>
/// <param name="Path">The document path within the workspace.</param>
/// <param name="HeadingPath">The section heading path.</param>
/// <param name="Content">The excerpt Markdown content.</param>
/// <param name="ContentHash">The chunk content hash.</param>
public sealed record DocumentExcerptModel(
    Guid DocumentId,
    Guid ChunkId,
    string Path,
    string HeadingPath,
    string Content,
    string ContentHash)
{
    /// <summary>The owning workspace identifier used for internal delivery attribution.</summary>
    [JsonIgnore]
    public Guid WorkspaceId { get; init; }

    /// <summary>The indexed document version, not the excerpt's <see cref="ContentHash"/>.</summary>
    [JsonIgnore]
    public string? IndexedContentHash { get; init; }
}
