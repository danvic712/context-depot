using ContextDepot.Domain.ActivityRecords;
using ContextDepot.Application.ActivityRecords.Dtos;

namespace ContextDepot.Application.ActivityRecords;

/// <summary>Groups the final knowledge references for one matched tool invocation.</summary>
public sealed class ActivityCallCapture
{
    /// <summary>Committed capture reference for the local activity writer only.</summary>
    public AgentSessions.Dtos.SessionCaptureReceipt? Receipt { get; set; }

    private readonly List<ActivityDeliveryReference> references = [];

    /// <summary>The safe error category, if classified before the MCP error mapping.</summary>
    public ActivityFailureCategory? ErrorCategory { get; set; }

    /// <summary>Remembers a delivered knowledge identity without retaining its content.</summary>
    public void Add(ActivityDeliveryReference reference)
    {
        if (reference.WorkspaceId != Guid.Empty && reference.KnowledgeId != Guid.Empty)
            references.Add(reference);
    }

    /// <summary>The knowledge references in the assembled result.</summary>
    public IReadOnlyList<ActivityDeliveryReference> References => references;
}
