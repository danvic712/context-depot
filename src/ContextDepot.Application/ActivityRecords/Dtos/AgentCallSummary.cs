namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>A matched MCP invocation, without arguments or response payload.</summary>
/// <param name="CallId">The invocation identifier.</param>
/// <param name="StartedAt">When the call started, in UTC.</param>
/// <param name="DurationMs">Elapsed invocation time in milliseconds, excluding activity persistence.</param>
/// <param name="ToolName">The registered MCP tool name.</param>
/// <param name="Outcome">One of succeeded, failed or canceled.</param>
/// <param name="AgentSource">The normalized, self-declared agent tag, if supplied and valid.</param>
/// <param name="AccessKey">The access key that authenticated the invocation.</param>
public record AgentCallSummary(Guid CallId, DateTimeOffset StartedAt, long DurationMs, string ToolName,
    string Outcome, string? AgentSource, ActivityAccessKey AccessKey);
