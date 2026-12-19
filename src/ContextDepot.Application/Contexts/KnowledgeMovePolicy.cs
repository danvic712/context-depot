using System.Linq.Expressions;
using ContextDepot.Application.Contexts.Enums;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Domain.Contexts;
using ContextDepot.Domain.Contexts.Enums;
using ContextDepot.Domain.Documents;
using ContextDepot.Domain.Reviews;

namespace ContextDepot.Application.Contexts;

/// <summary>Shared eligibility, destination uniqueness and ownership boundaries for single-item moves.</summary>
public static class KnowledgeMovePolicy
{
    /// <summary>Reject same-space transfers, inactive sources and stale reader snapshots.</summary>
    public static void RequireCurrent(Guid source, Guid target, bool active, DateTimeOffset actual, DateTimeOffset expected)
    {
        if (!active || source == target || actual != expected)
            throw new ContextDepotApplicationException(ApplicationErrorCodes.KnowledgeMoveSourceChanged);
    }

    /// <summary>Identify the natural identity used by ordinary unkeyed writes.</summary>
    public static UnkeyedDuplicatePolicy Identity(ContextItem item) => item.Kind switch
    {
        ContextKind.Fact or ContextKind.Preference or ContextKind.Decision or ContextKind.Goal => UnkeyedDuplicatePolicy.ExactContent,
        ContextKind.Event when !string.IsNullOrWhiteSpace(item.SourceRef) => UnkeyedDuplicatePolicy.SourceIdentity,
        _ => UnkeyedDuplicatePolicy.None
    };

    /// <summary>Guard both active keys and the uniqueness assumed by subsequent unkeyed saves.</summary>
    public static Expression<Func<ContextItem, bool>> Conflicts(ContextItem item, Guid target)
    {
        var identity = Identity(item);
        return x => x.WorkspaceId == target && x.Status == ContextStatus.Active &&
            ((item.Key != null && x.Key == item.Key) || (x.Kind == item.Kind &&
              ((identity == UnkeyedDuplicatePolicy.ExactContent && x.Content == item.Content) ||
               (identity == UnkeyedDuplicatePolicy.SourceIdentity && x.SourceType == item.SourceType && x.SourceRef == item.SourceRef))));
    }

    /// <summary>Archived documents also reserve their relative paths.</summary>
    public static Expression<Func<Document, bool>> Occupied(Guid target, string path) =>
        x => x.WorkspaceId == target && x.Path == path;

    /// <summary>Invalidate capture snapshots in both spaces inside the caller's transaction.</summary>
    public static async Task AdvanceRevisionsAsync(Guid source, Guid target, Func<Guid, CancellationToken, Task> advance,
        CancellationToken ct)
    {
        await advance(source, ct);
        await advance(target, ct);
    }

    /// <summary>Only remove reviews tied to the moved context in its previous workspace.</summary>
    public static Expression<Func<ReviewIssue, bool>> RelatedReviews(Guid source, Guid id) =>
        x => x.WorkspaceId == source && (x.Targets.Any(t => t.ContextId == id) ||
            x.Actions.Any(a => a.TargetId == id || a.ResultContextId == id));
}
