using ContextDepot.Application.Shared.Dtos;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Persisted evidence only; enabled periods do not imply continuous successful recording.</summary>
public sealed record ActivityCoverageEvidence(ActivityCollectionBoundary? PriorBoundary,
    IReadOnlyList<ActivityCollectionBoundary> Boundaries, DateTimeOffset? FirstObserved, DateTimeOffset? LastObserved);
