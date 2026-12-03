namespace ContextDepot.Domain.ActivityRecords;

/// <summary>Whether a count covers one version or all versions.</summary>
public enum ActivityAggregateLevel
{
    /// <summary>Aggregates across all versions (`all`).</summary>
    Overall,

    /// <summary>Aggregates a specific Markdown version bucket.</summary>
    Version
}
