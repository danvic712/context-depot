using System.Text.Json;
using ContextDepot.Application.Embeddings;
using ContextDepot.Application.Embeddings.Dtos;
using ContextDepot.Domain.Contexts.Enums;

namespace ContextDepot.Application.IndexRepair.Dtos;

public sealed record ContextEmbeddingRepairCandidate(
    Guid ContextItemId,
    Guid WorkspaceId,
    string WorkspacePath,
    ContextKind Kind,
    string? Key,
    string? Title,
    string TagsJson,
    string Content,
    string? StoredFingerprint = null,
    long? SourceVersion = null)
{
    /// <summary>Build the canonical input shared by index repair and capture coverage.</summary>
    public string BuildInput(ContextEmbeddingTextBuilder builder) =>
        builder.Build(new ContextEmbeddingSource(WorkspacePath, Kind, Key, Title, ParseTags(TagsJson), Content));

    private static IReadOnlyList<string> ParseTags(string tagsJson)
    {
        try
        {
            return JsonSerializer.Deserialize<string[]>(tagsJson) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
