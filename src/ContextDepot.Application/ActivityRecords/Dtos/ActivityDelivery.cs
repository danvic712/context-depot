using ContextDepot.Domain.ActivityRecords;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>A knowledge reference in the assembled response, not evidence of receipt or adoption.</summary>
/// <param name="Id">The stable delivery identifier.</param>
/// <param name="CallId">The owning call identifier.</param>
/// <param name="WorkspaceId">The knowledge's workspace at delivery time.</param>
/// <param name="ContextItemId">The historical Context ID, or <see langword="null"/> for Markdown.</param>
/// <param name="DocumentId">The historical Markdown document ID, or <see langword="null"/> for Context.</param>
/// <param name="Presentation">The way knowledge appeared in the response.</param>
/// <param name="ServedAt">When the successful response was assembled.</param>
/// <param name="VersionBuckets">Distinct Markdown SHA-256 hashes or <c>unknown</c>; empty for Context.</param>
public sealed record ActivityDelivery(Guid Id, Guid CallId, Guid WorkspaceId, Guid? ContextItemId,
    Guid? DocumentId, KnowledgePresentation Presentation, DateTimeOffset ServedAt, string[] VersionBuckets);
