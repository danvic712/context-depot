using System.ComponentModel;

namespace ContextDepot.Application.Contexts.Dtos;

/// <summary>Destination and optimistic concurrency checks for a single transfer.</summary>
public sealed record KnowledgeMove(
    [property: Description("Destination workspace ID, different from the current owner.")] Guid WorkspaceId,
    [property: Description("Exact updatedAt timestamp returned by the reader.")] DateTimeOffset ExpectedUpdatedAt,
    [property: Description("Required for documents. Canonical content hash from the preview.")] string? ContentHash = null,
    [property: Description("Required true for contexts to remove associated reviews, capture evidence and version links.")] bool ConfirmCleanup = false);
