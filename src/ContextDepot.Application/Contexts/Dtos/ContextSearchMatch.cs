using ContextDepot.Application.Retrieval.Enums;
using System.Text.Json.Serialization;
using ContextDepot.Domain.Contexts.Enums;
using SearchMatchType = ContextDepot.Application.Retrieval.Enums.MatchType;

namespace ContextDepot.Application.Contexts.Dtos;

/// <summary>A structured context match returned by explicit search.</summary>
/// <param name="ContextId">The context item identifier.</param>
/// <param name="Workspace">The owning workspace path.</param>
/// <param name="Kind">The context category.</param>
/// <param name="Key">The optional logical key within the workspace.</param>
/// <param name="Title">The optional context title.</param>
/// <param name="Content">The context content.</param>
/// <param name="MatchType">The retrieval mode that matched the item.</param>
/// <param name="Ordinal">The one-based rank ordinal.</param>
public sealed record ContextSearchMatch(
    Guid ContextId,
    string Workspace,
    ContextKind Kind,
    string? Key,
    string? Title,
    string Content,
    SearchMatchType MatchType,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Ordinal = null)
{
    /// <summary>Internal signal for the authorized Web projection only.</summary>
    [JsonIgnore]
    public bool SemanticMatch { get; init; }

    /// <summary>The owning workspace identifier used for internal delivery attribution.</summary>
    [JsonIgnore]
    public Guid WorkspaceId { get; init; }
}
