using System.ComponentModel;

namespace ContextDepot.Application.Reviews.Dtos;

/// <summary>Trusted management contract for scan data. Identifiers are scoped to the authorized workspace.</summary>
public sealed record ReviewScan(
    [property: Description("Workspace boundary, excluding descendants.")]
    Guid WorkspaceId,
    [property: Description("Opaque continuation from the preceding response with unchanged filters.")]
    string? Cursor = null);
