using ContextDepot.Application.ActivityRecords;

namespace ContextDepot.Infrastructure.ActivityRecords;

/// <summary>Aggregate before paging so result filters never hide other turns of the same session.</summary>
internal sealed class CaptureSessionGroup
{
    public required string GroupId { get; init; }
    public required string Source { get; init; }
    public required string Anchor { get; init; }
    public required string Key { get; init; }
    public DateTimeOffset Last { get; init; }
    public int Workspaces { get; init; }
    public bool Unbound { get; init; }
    public string? Label { get; init; }
    public int Total { get; init; }
    public int Created { get; init; }
    public int Reused { get; init; }
    public int Excluded { get; init; }
    public bool Waiting { get; init; }
    public bool Failed { get; init; }
    public bool Unknown { get; init; }
    public bool Awaiting { get; init; }
    public bool Unmatched { get; init; }

    internal static IQueryable<CaptureReadRow> InScope(IQueryable<CaptureReadRow> rows, string groupId, CaptureLocator scope)
    {
        var session = rows.Where(x => x.GroupId == groupId);
        if (scope.Workspace.HasValue) session = session.Where(x => x.WorkspaceId == scope.Workspace);
        if (scope.Unbound) session = session.Where(x => x.WorkspaceId == null);
        return scope.From.HasValue
            ? session.Where(x => x.Received >= scope.From && x.Received < scope.To)
            : session;
    }

    internal static IQueryable<CaptureSessionGroup> Query(IQueryable<CaptureReadRow> rows, string? result)
    {
        var groups = rows.GroupBy(x => new { x.GroupId, x.Source }).Select(g => new CaptureSessionGroup
        {
            GroupId = g.Key.GroupId, Source = g.Key.Source, Anchor = g.Max(x => x.Id.ToString())!,
            Key = g.Max(x => x.KeyId.ToString())!, Last = g.Max(x => x.Received),
            Workspaces = g.Where(x => x.WorkspaceId != null).Select(x => x.WorkspaceId).Distinct().Count(),
            Unbound = g.Any(x => x.WorkspaceId == null), Label = g.Max(x => x.Label),
            Total = g.Count(), Created = g.Sum(x => x.Created), Reused = g.Sum(x => x.Reused),
            Excluded = g.Sum(x => x.Excluded), Waiting = g.Any(x => x.Waiting),
            Failed = g.Any(x => x.Status == "failed" || x.Status == "incomplete"),
            Awaiting = g.Any(x => x.Status == "awaitingWorkspace"),
            Unmatched = g.Any(x => x.Status == "noMatch" || x.Status == "ambiguous"),
            Unknown = g.Any(x => x.Status == "unknown")
        });
        return result switch
        {
            CaptureResultFilter.NoCreated => groups.Where(x => x.Created == 0 && !x.Waiting && !x.Failed && !x.Unknown),
            CaptureResultFilter.HasReused => groups.Where(x => x.Reused > 0),
            CaptureResultFilter.HasCreated => groups.Where(x => x.Created > 0),
            CaptureResultFilter.HasExclusions => groups.Where(x => x.Excluded > 0),
            CaptureResultFilter.Awaiting => groups.Where(x => x.Awaiting),
            CaptureResultFilter.Unmatched => groups.Where(x => x.Unmatched),
            CaptureResultFilter.Waiting => groups.Where(x => x.Waiting),
            CaptureResultFilter.Failed => groups.Where(x => x.Failed),
            CaptureResultFilter.Unknown => groups.Where(x => x.Unknown),
            null => groups,
            _ => throw new ArgumentOutOfRangeException(nameof(result))
        };
    }
}
