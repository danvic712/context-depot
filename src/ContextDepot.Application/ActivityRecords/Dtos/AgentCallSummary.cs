using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>A matched MCP invocation, without arguments or response payload.</summary>
/// <param name="TraceId">The 32-digit lowercase W3C trace ID.</param>
/// <param name="SpanId">The 16-digit lowercase W3C span ID.</param>
/// <param name="StartedAt">When the call started, in UTC.</param>
/// <param name="DurationMs">Elapsed invocation time in milliseconds, excluding activity persistence.</param>
/// <param name="ToolName">The registered MCP tool name.</param>
/// <param name="Outcome">One of succeeded, failed or canceled.</param>
/// <param name="AgentSource">The normalized, self-declared agent tag, if supplied and valid.</param>
/// <param name="AccessKey">The access key that authenticated the invocation.</param>
public record AgentCallSummary(
    [property: Description("The 32-digit lowercase W3C trace ID.")] string TraceId,
    [property: Description("The 16-digit lowercase W3C span ID.")] string SpanId,
    [property: Description("When the call started, in UTC.")] DateTimeOffset StartedAt,
    [property: Description("Elapsed invocation time in milliseconds, excluding activity persistence.")] long DurationMs,
    [property: Description("The registered MCP tool name.")] string ToolName,
    [property: Description("One of succeeded, failed or canceled.")] string Outcome,
    [property: Description("The normalized, self-declared agent tag, if supplied and valid.")] string? AgentSource,
    [property: Description("The access key that authenticated the invocation.")] ActivityAccessKey AccessKey);
