namespace ContextDepot.Infrastructure.ActivityRecords;

// Read-only projection of the MCP scope; attributes remain the only writable source.
internal sealed class ActivitySpanRead
{
    public required byte[] TraceId { get; init; }
    public required byte[] SpanId { get; init; }
    public required Guid AccessKeyId { get; init; }
    public string? AgentSource { get; init; }
    public required string ToolName { get; init; }
    public required long StartTimeUnixNano { get; init; }
    public required long EndTimeUnixNano { get; init; }
    public required string Outcome { get; init; }
    public string? ErrorCategory { get; init; }
}
