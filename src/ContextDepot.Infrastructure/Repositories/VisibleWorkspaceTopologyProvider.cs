using ContextDepot.Application.Workspaces;
using ContextDepot.Domain.Workspaces;
using Microsoft.EntityFrameworkCore;

namespace ContextDepot.Infrastructure.Repositories;

public sealed class VisibleWorkspaceTopologyProvider(ContextDepotDbContext db)
{
    private VisibleWorkspaceTree? snapshot;

    internal async Task<VisibleWorkspaceTree> GetAsync(CancellationToken cancellationToken) =>
        snapshot ??= await ReadAsync(cancellationToken);

    // Snapshot-backed consumers must bypass any topology cached before their transaction.
    internal async Task<VisibleWorkspaceTree> ReadAsync(CancellationToken cancellationToken)
    {
        var workspaces = await db.Workspaces.AsNoTracking().ToArrayAsync(cancellationToken);
        var topology = new WorkspaceTopology(workspaces.Select(workspace =>
            new WorkspaceTreeNode(workspace.Id, workspace.ParentWorkspaceId, workspace.Slug)));
        return new VisibleWorkspaceTree(workspaces, topology);
    }

    internal void Invalidate() => snapshot = null;
}

internal sealed record VisibleWorkspaceTree(IReadOnlyList<Workspace> Workspaces, WorkspaceTopology Topology);
