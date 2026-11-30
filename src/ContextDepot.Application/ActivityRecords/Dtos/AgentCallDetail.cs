namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>A matched MCP invocation with an optional safe failure classification.</summary>
/// <param name="CallId">The invocation identifier.</param>
/// <param name="StartedAt">When the call started, in UTC.</param>
/// <param name="DurationMs">Elapsed invocation time in milliseconds, excluding activity persistence.</param>
/// <param name="ToolName">The registered MCP tool name.</param>
/// <param name="Outcome">One of succeeded, failed or canceled.</param>
/// <param name="AgentSource">The normalized, self-declared agent tag, if supplied and valid.</param>
/// <param name="AccessKey">The access key that authenticated the invocation.</param>
/// <param name="ErrorCategory">The allowlisted failure category, if available; never an error message.</param>
public sealed record AgentCallDetail(Guid CallId, DateTimeOffset StartedAt, long DurationMs, string ToolName,
    string Outcome, string? AgentSource, ActivityAccessKey AccessKey, string? ErrorCategory)
    : AgentCallSummary(CallId, StartedAt, DurationMs, ToolName, Outcome, AgentSource, AccessKey);
