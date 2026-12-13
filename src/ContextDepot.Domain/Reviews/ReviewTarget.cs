using ContextDepot.Domain.Contexts;
using ContextDepot.Domain.Workspaces;

namespace ContextDepot.Domain.Reviews;

/// <summary>Persistent ReviewTarget metadata, excluding capture text and credentials.</summary>
public sealed class ReviewTarget
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid IssueId { get; set; }
    public Guid ContextId { get; set; }
    public string SnapshotHash { get; set; } = string.Empty;
    public ContextItem Context { get; set; } = null!;
}
