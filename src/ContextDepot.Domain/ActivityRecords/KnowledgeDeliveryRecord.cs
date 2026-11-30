namespace ContextDepot.Domain.ActivityRecords;

/// <summary>A persisted knowledge delivery fact.</summary>
public sealed class KnowledgeDeliveryRecord
{
    /// <summary>The unique delivery identifier (`deliveryId`).</summary>
    public Guid Id { get; set; }

    /// <summary>The originating MCP call identifier.</summary>
    public Guid CallId { get; set; }

    /// <summary>The historical owning workspace identifier.</summary>
    public Guid WorkspaceId { get; set; }

    /// <summary>The delivered structured context identifier, mutually exclusive with <see cref="DocumentId"/>.</summary>
    public Guid? ContextItemId { get; set; }

    /// <summary>The delivered Markdown document identifier, mutually exclusive with <see cref="ContextItemId"/>.</summary>
    public Guid? DocumentId { get; set; }

    /// <summary>The knowledge presentation code (`contextResult`, `contextDetail`, `excerpt` or `fullDocument`).</summary>
    public required string Presentation { get; set; }

    /// <summary>The UTC timestamp when the server assembled the successful response.</summary>
    public DateTimeOffset ServedAt { get; set; }

    /// <summary>The normalized distinct version buckets (empty for contexts; at least one hash or `unknown` for documents).</summary>
    public required string[] VersionBuckets { get; set; }
}
