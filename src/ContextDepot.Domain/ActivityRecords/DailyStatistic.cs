namespace ContextDepot.Domain.ActivityRecords;

/// <summary>A rebuildable aggregate over one UTC day and knowledge dimension.</summary>
public sealed class DailyStatistic
{
    /// <summary>The technical primary key for the daily rollup row.</summary>
    public Guid Id { get; set; }

    /// <summary>The UTC calendar day derived from the delivery timestamp.</summary>
    public DateOnly UtcDay { get; set; }

    /// <summary>The historical owning workspace identifier.</summary>
    public Guid WorkspaceId { get; set; }

    /// <summary>The knowledge kind code (`context` or `document`).</summary>
    public required string ContentKind { get; set; }

    /// <summary>The context item or document identifier.</summary>
    public Guid KnowledgeId { get; set; }

    /// <summary>The aggregation level code (`overall` or `version`).</summary>
    public required string AggregateLevel { get; set; }

    /// <summary>The version bucket (`all`, `unknown` or a lowercase SHA-256 hash).</summary>
    public required string VersionBucket { get; set; }

    /// <summary>The source MCP tool name.</summary>
    public required string ToolName { get; set; }

    /// <summary>The knowledge presentation code.</summary>
    public required string Presentation { get; set; }

    /// <summary>The total delivery count for this dimension tuple (at least 1).</summary>
    public long ServedCount { get; set; }

    /// <summary>The maximum delivery timestamp observed for this dimension tuple.</summary>
    public DateTimeOffset LastServedAt { get; set; }
}
