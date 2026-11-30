namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>One distinct knowledge reference included in a successful call result.</summary>
/// <param name="DeliveryId">The delivery identifier.</param>
/// <param name="CallId">The originating invocation identifier.</param>
/// <param name="ServedAt">When the server assembled the successful result, in UTC.</param>
/// <param name="ToolName">The registered MCP tool name.</param>
/// <param name="Presentation">One of contextResult, contextDetail, excerpt or fullDocument.</param>
/// <param name="Knowledge">The knowledge reference.</param>
/// <param name="Versions">Attributed document versions, empty for contexts.</param>
public sealed record KnowledgeDelivery(Guid DeliveryId, Guid CallId, DateTimeOffset ServedAt, string ToolName,
    string Presentation, ActivityKnowledge Knowledge, IReadOnlyList<ActivityVersion> Versions);
