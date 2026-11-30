namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>The paged delivery rows, version options, totals and coverage evidence read together.</summary>
public sealed record ActivityKnowledgeRead(ActivityKnowledge Knowledge, ActivityPage<KnowledgeDelivery> Deliveries,
    ActivityWindow Window, ActivityCoverageEvidence Evidence, IReadOnlyList<ActivityDeliveryTotal> Totals, IReadOnlyList<ActivityVersion> AvailableVersions);
