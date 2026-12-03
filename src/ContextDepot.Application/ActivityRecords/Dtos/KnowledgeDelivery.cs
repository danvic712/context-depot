using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>One distinct knowledge reference included in a successful call result.</summary>
/// <param name="TraceId">The 32-digit lowercase W3C trace ID.</param>
/// <param name="SpanId">The 16-digit lowercase W3C span ID.</param>
/// <param name="EventIndex">The zero-based position in the span event array.</param>
/// <param name="ServedAt">When the server assembled the successful result, in UTC.</param>
/// <param name="ToolName">The registered MCP tool name.</param>
/// <param name="Presentation">One of contextResult, contextDetail, excerpt or fullDocument.</param>
/// <param name="Knowledge">The knowledge reference.</param>
/// <param name="Versions">Attributed document versions, empty for contexts.</param>
public sealed record KnowledgeDelivery(
    [property: Description("The 32-digit lowercase W3C trace ID.")] string TraceId,
    [property: Description("The 16-digit lowercase W3C span ID.")] string SpanId,
    [property: Description("The zero-based position in the span event array.")] int EventIndex,
    [property: Description("When the server assembled the successful result, in UTC.")] DateTimeOffset ServedAt,
    [property: Description("The registered MCP tool name.")] string ToolName,
    [property: Description("One of contextResult, contextDetail, excerpt or fullDocument.")] string Presentation,
    [property: Description("The knowledge reference.")] ActivityKnowledge Knowledge,
    [property: Description("Attributed document versions, empty for contexts.")] IReadOnlyList<ActivityVersion> Versions);
