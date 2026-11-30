using ContextDepot.Domain.ActivityRecords;
using ContextDepot.Application.ActivityRecords.Dtos;
using ContextDepot.Application.Shared.Runtime.Contracts;

namespace ContextDepot.Application.ActivityRecords;

/// <summary>Groups the final knowledge references for one matched tool invocation.</summary>
public sealed class ActivityCallCapture(Guid id, IIdGenerator idGenerator)
{
    private readonly List<ActivityDeliveryReference> references = [];

    /// <summary>The call ID, assigned once before the invocation starts.</summary>
    public Guid Id { get; } = id;

    /// <summary>The safe error category, if classified before the MCP error mapping.</summary>
    public ActivityFailureCategory? ErrorCategory { get; set; }

    /// <summary>Remembers a delivered knowledge identity without retaining its content.</summary>
    public void Add(ActivityDeliveryReference reference)
    {
        if (reference.WorkspaceId != Guid.Empty && reference.KnowledgeId != Guid.Empty)
            references.Add(reference);
    }

    /// <summary>Converts final response references to delivery rows for the activity writer.</summary>
    public IReadOnlyList<ActivityDelivery> GetDeliveries(DateTimeOffset servedAt) => references
        .Select(reference => new ActivityDelivery(idGenerator.NewId(), Id, reference.WorkspaceId,
            reference.Presentation.IsDocument() ? null : reference.KnowledgeId,
            reference.Presentation.IsDocument() ? reference.KnowledgeId : null,
            reference.Presentation, servedAt, reference.ContentHash is { } hash ? [hash] : []))
        .ToArray();
}
