using System.ComponentModel;

namespace ContextDepot.Application.Reviews.Dtos;

/// <summary>Trusted management contract for count data. Identifiers are scoped to the authorized workspace.</summary>
public sealed record ReviewCount(
    [property: Description("Workspace boundary, excluding descendants.")]
    Guid WorkspaceId,
    [property: Description("Number of distinct visible issues due for review.")]
    int OpenCount);
