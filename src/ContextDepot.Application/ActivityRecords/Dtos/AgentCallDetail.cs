using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>A matched MCP invocation with an optional safe failure classification.</summary>
/// <param name="TraceId">The 32-digit lowercase W3C trace ID.</param>
/// <param name="SpanId">The 16-digit lowercase W3C span ID.</param>
/// <param name="StartedAt">When the call started, in UTC.</param>
/// <param name="DurationMs">Elapsed invocation time in milliseconds, excluding activity persistence.</param>
/// <param name="ToolName">The registered MCP tool name.</param>
/// <param name="Outcome">One of succeeded, failed or canceled.</param>
/// <param name="AgentSource">The normalized, self-declared agent tag, if supplied and valid.</param>
/// <param name="AccessKey">The access key that authenticated the invocation.</param>
/// <param name="ErrorCategory">The allowlisted failure category, if available; never an error message.</param>
public sealed record AgentCallDetail(string TraceId, string SpanId, DateTimeOffset StartedAt, long DurationMs, string ToolName,
    string Outcome, string? AgentSource, ActivityAccessKey AccessKey,
    [property: Description("The allowlisted failure category, if available; never an error message.")] string? ErrorCategory)
    : AgentCallSummary(TraceId, SpanId, StartedAt, DurationMs, ToolName, Outcome, AgentSource, AccessKey);
