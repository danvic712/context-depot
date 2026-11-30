namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Usage totals, version options and the first delivery page from one consistent read.</summary>
/// <param name="AsOf">The server UTC time used to evaluate the query.</param>
/// <param name="Coverage">What is known about observation in the requested date interval.</param>
/// <param name="Knowledge">The current metadata of the requested knowledge.</param>
/// <param name="ServedCount">The recorded count, or null when there is no reliable zero or observed count.</param>
/// <param name="RepeatServedCount">Recorded count minus one (at least zero), or null if the count is null.</param>
/// <param name="LastServedAt">The most recent matching delivery timestamp, if any.</param>
/// <param name="ByTool">Recorded counts by tool.</param>
/// <param name="ByPresentation">Recorded counts by presentation.</param>
/// <param name="AdoptionStatus">Always notObserved; delivery is not adoption.</param>
/// <param name="AvailableVersions">Version options for the entire interval, independently of the selected version.</param>
/// <param name="Deliveries">The first page of matching deliveries.</param>
public sealed record KnowledgeUsageStatistics(DateTimeOffset AsOf, ActivityCoverage Coverage, ActivityKnowledge Knowledge,
    long? ServedCount, long? RepeatServedCount, DateTimeOffset? LastServedAt, IReadOnlyList<ActivityToolCount> ByTool,
    IReadOnlyList<ActivityPresentationCount> ByPresentation, string AdoptionStatus, IReadOnlyList<ActivityVersion> AvailableVersions,
    ActivityPage<KnowledgeDelivery> Deliveries);
