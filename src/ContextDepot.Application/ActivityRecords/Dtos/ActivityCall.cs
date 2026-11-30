using ContextDepot.Domain.ActivityRecords;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>A matched, authenticated MCP tool invocation. An audit retry reuses <paramref name="Id"/>.</summary>
public sealed record ActivityCall(Guid Id, Guid AccessKeyId, string? AgentSource, string ToolName,
    DateTimeOffset StartedAt, long DurationMs, ActivityOutcome Outcome, ActivityFailureCategory? ErrorCategory);
