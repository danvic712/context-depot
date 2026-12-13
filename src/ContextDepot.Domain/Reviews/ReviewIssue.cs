using ContextDepot.Domain.Contexts;
using ContextDepot.Domain.Workspaces;

namespace ContextDepot.Domain.Reviews;

/// <summary>Persistent ReviewIssue metadata, excluding capture text and credentials.</summary>
public sealed class ReviewIssue
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public string Source { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public string Priority { get; set; } = string.Empty;
    public string Fingerprint { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? RemindAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public Guid? SourceAccessKeyId { get; set; }
    public Guid? UserEventId { get; set; }
    public int[]? CandidateIndices { get; set; }
    public DateTimeOffset? EvidenceExpiresAt { get; set; }
    public string? ConflictOrigin { get; set; }
    public string ComparisonStatus { get; set; } = string.Empty;
    public string? ObsoleteReason { get; set; }
    public List<ReviewTarget> Targets { get; } = [];
    public List<ReviewAction> Actions { get; } = [];
    public Workspace Workspace { get; set; } = null!;
}
