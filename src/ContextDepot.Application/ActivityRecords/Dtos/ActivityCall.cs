using ContextDepot.Domain.ActivityRecords;
using ContextDepot.Domain.Telemetry;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>A completed, matched and authenticated MCP tool invocation with a stable W3C identity.</summary>
public sealed record ActivityCall(SpanIdentity Identity, byte[]? ParentSpanId, Guid AccessKeyId, string? AgentSource, string ToolName,
    DateTimeOffset StartedAt, TimeSpan Elapsed, ActivityOutcome Outcome, ActivityFailureCategory? ErrorCategory)
{
    /// <summary>Local-only reference, never part of exported telemetry.</summary>
    public AgentSessions.Dtos.SessionCaptureReceipt? Receipt { get; init; }
}
