namespace ContextDepot.Domain.ActivityRecords;

/// <summary>A persisted MCP call fact.</summary>
public sealed class AgentCall
{
    /// <summary>The unique call identifier (`callId`).</summary>
    public Guid Id { get; set; }

    /// <summary>The historical access key identifier that authenticated the call.</summary>
    public Guid AccessKeyId { get; set; }

    /// <summary>The normalized client-declared agent source tag, or <see langword="null"/> when absent or invalid.</summary>
    public string? AgentSource { get; set; }

    /// <summary>The matched registered MCP tool name.</summary>
    public required string ToolName { get; set; }

    /// <summary>The UTC timestamp when the call entered the filter.</summary>
    public DateTimeOffset StartedAt { get; set; }

    /// <summary>The non-negative execution duration in milliseconds, excluding audit persistence.</summary>
    public long DurationMs { get; set; }

    /// <summary>The terminal outcome code (`succeeded`, `failed` or `canceled`).</summary>
    public required string Outcome { get; set; }

    /// <summary>The allowlisted error category when <see cref="Outcome"/> is `failed`.</summary>
    public string? ErrorCategory { get; set; }
}
