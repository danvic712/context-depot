using ContextDepot.Domain.ActivityRecords;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>A reference taken from one item in the final successful MCP result.</summary>
public readonly record struct ActivityDeliveryReference(Guid WorkspaceId, Guid KnowledgeId, KnowledgePresentation Presentation, string? ContentHash = null);
