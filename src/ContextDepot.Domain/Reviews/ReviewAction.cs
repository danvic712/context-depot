using ContextDepot.Domain.Contexts;
using ContextDepot.Domain.Workspaces;

namespace ContextDepot.Domain.Reviews;

/// <summary>Persistent ReviewAction metadata, excluding capture text and credentials.</summary>
public sealed class ReviewAction
{
    public Guid Id { get; set; }
    public Guid IssueId { get; set; }
    public Guid RequestId { get; set; }
    public string CommandHash { get; set; } = string.Empty;
    public string Actor { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public DateTimeOffset ActedAt { get; set; }
    public Guid? TargetId { get; set; }
    public Guid? ResultContextId { get; set; }
    public string ResultStatus { get; set; } = string.Empty;
    public int ResultVersion { get; set; }
    public DateTimeOffset? RemindAt { get; set; }
}
