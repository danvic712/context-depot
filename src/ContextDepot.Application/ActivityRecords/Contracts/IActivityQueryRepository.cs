using ContextDepot.Domain.Telemetry;
using ContextDepot.Application.ActivityRecords.Dtos;
using ContextDepot.Application.Shared.Dtos;

namespace ContextDepot.Application.ActivityRecords.Contracts;

/// <summary>Read-only persistence for activity queries. Compound reads must share a database snapshot.</summary>
public interface IActivityQueryRepository
{
    /// <summary>Establishes a snapshot before resolving the UTC window and returns the call page and coverage evidence from it.</summary>
    /// <remarks>The list and coverage use call start times. A knowledge scope must resolve to a visible resource;
    /// otherwise the query raises the corresponding knowledge not-found error.</remarks>
    Task<(ActivityPage<AgentCallSummary> Page, ActivityWindow Window, ActivityCoverageEvidence Evidence)> ListCallsAsync(
        AgentCallQuery query, CancellationToken cancellationToken);

    /// <summary>Reads a historical call, or null when it is missing.</summary>
    Task<AgentCallDetail?> FindCallAsync(SpanIdentity identity, CancellationToken cancellationToken);

    /// <summary>Reads all knowledge delivered by a call, or null if the call does not exist.</summary>
    Task<ActivityPage<KnowledgeDelivery>?> ListCallDeliveriesAsync(SpanIdentity identity, PaginationQuery pagination,
        CancellationToken cancellationToken);

    /// <summary>Establishes a snapshot before resolving the UTC window; reads deliveries and optionally aggregates and versions, or null if knowledge is missing.</summary>
    Task<ActivityKnowledgeRead?> ReadKnowledgeAsync(KnowledgeActivityQuery query, bool includeStatistics,
        CancellationToken cancellationToken);
}
