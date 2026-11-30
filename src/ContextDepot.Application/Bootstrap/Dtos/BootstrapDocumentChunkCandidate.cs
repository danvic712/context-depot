using System.Text.Json.Serialization;

namespace ContextDepot.Application.Bootstrap.Dtos;

/// <summary>A document chunk candidate retrieved during bootstrap or search.</summary>
/// <param name="Id">The chunk identifier.</param>
/// <param name="DocumentId">The owning document identifier.</param>
/// <param name="WorkspaceId">The owning workspace identifier.</param>
/// <param name="Ordinal">The chunk ordinal within the document.</param>
/// <param name="Path">The document path within the workspace.</param>
/// <param name="Title">The document title.</param>
/// <param name="HeadingPath">The section heading path.</param>
/// <param name="Content">The chunk Markdown content.</param>
/// <param name="ContentHash">The chunk content hash.</param>
/// <param name="UpdatedAt">The chunk update timestamp.</param>
public sealed record BootstrapDocumentChunkCandidate(
    Guid Id,
    Guid DocumentId,
    Guid WorkspaceId,
    int Ordinal,
    string Path,
    string Title,
    string HeadingPath,
    string Content,
    string ContentHash,
    DateTimeOffset UpdatedAt)
{
    /// <summary>The indexed document version projected from the joined Document in the same statement as the chunk content.</summary>
    [JsonIgnore]
    public string? IndexedContentHash { get; init; }
}
