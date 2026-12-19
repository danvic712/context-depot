using System.Data;
using ContextDepot.Infrastructure.Markdown;
using ContextDepot.Application.Shared.Runtime.Contracts;
using ContextDepot.Application.Workspaces;
using ContextDepot.Application.Workspaces.Contracts;
using ContextDepot.Application.Workspaces.Dtos;
using ContextDepot.Application.Workspaces.Enums;
using ContextDepot.Domain.Workspaces;
using ContextDepot.Infrastructure.VectorStore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ContextDepot.Infrastructure.Repositories;

public sealed partial class WorkspaceRepository(
    ContextDepotDbContext db,
    IIdGenerator idGenerator,
    IWorkspaceAccessContext workspaceAccess,
    VisibleWorkspaceTopologyProvider topologyProvider,
    FileSystemMarkdownStore markdown,
    IOptions<PostgreSqlVectorStoreOptions> vectorOptions) : IWorkspaceRepository
{
    public async Task<WorkspaceTopology> LoadVisibleTopologyAsync(CancellationToken cancellationToken) =>
        (await topologyProvider.GetAsync(cancellationToken)).Topology;

    public Task<Workspace?> GetByIdAsync(Guid workspaceId, CancellationToken cancellationToken) =>
        workspaceAccess.CanAccess(workspaceId)
            ? db.Workspaces.AsNoTracking().SingleOrDefaultAsync(
                x => x.Id == workspaceId,
                cancellationToken)
            : Task.FromResult<Workspace?>(null);

    public async Task<WorkspacePathLookup?> GetByIdWithPathAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        if (!workspaceAccess.CanAccess(workspaceId))
        {
            return null;
        }

        var tree = await topologyProvider.GetAsync(cancellationToken);
        var workspace = tree.Workspaces.SingleOrDefault(x => x.Id == workspaceId);
        if (workspace is null)
        {
            return null;
        }

        return new WorkspacePathLookup(workspace, tree.Topology.Paths[workspace.Id]);
    }

    public async Task<Workspace?> GetByPathAsync(string normalizedPath, CancellationToken cancellationToken)
    {
        var tree = await topologyProvider.GetAsync(cancellationToken);
        if (!tree.Topology.TryGetId(normalizedPath, out var workspaceId) || !workspaceAccess.CanAccess(workspaceId))
        {
            return null;
        }

        return tree.Workspaces.SingleOrDefault(workspace => workspace.Id == workspaceId);
    }

    public async Task<IReadOnlyList<WorkspacePathLookup>> ListWithPathsAsync(string? parentPath, CancellationToken cancellationToken)
    {
        var tree = await topologyProvider.GetAsync(cancellationToken);
        Guid? parentId = null;
        if (!string.IsNullOrWhiteSpace(parentPath))
        {
            if (!tree.Topology.TryGetId(parentPath, out var resolvedParentId))
            {
                return [];
            }

            parentId = resolvedParentId;
        }

        return tree.Workspaces
            .Where(x => x.ParentWorkspaceId == parentId && workspaceAccess.CanAccess(x.Id))
            .OrderBy(x => x.Slug)
            .Select(x => new WorkspacePathLookup(x, tree.Topology.Paths[x.Id]))
            .ToArray();
    }

    /// <summary>Reuses the request's topology snapshot while retaining workspace grant filtering.</summary>
    public async Task<IReadOnlyList<WorkspacePathLookup>> ListVisibleWithPathsAsync(CancellationToken cancellationToken)
    {
        var tree = await topologyProvider.GetAsync(cancellationToken);
        return tree.Workspaces
            .Where(workspace => workspaceAccess.CanAccess(workspace.Id))
            .OrderBy(workspace => tree.Topology.Paths[workspace.Id], StringComparer.Ordinal)
            .Select(workspace => new WorkspacePathLookup(workspace, tree.Topology.Paths[workspace.Id]))
            .ToArray();
    }

    // Compatibility for existing repository callers; all decisions live in Application.
    public async Task<WorkspaceUpsertPersistenceResult> UpsertPathAsync(
        string normalizedPath, string name, string? description, string metadataJson,
        bool createMissingParents, DateTimeOffset now, CancellationToken cancellationToken)
    {
        try
        {
            var plan = await new WorkspaceWriter(this, idGenerator, workspaceAccess).UpsertAsync(
                new UpsertWorkspaceCommand(normalizedPath, name, description, metadataJson, createMissingParents), now, cancellationToken);
            return new(plan.Target.Workspace, plan.Outcome);
        }
        catch (ContextDepot.Application.Shared.Exceptions.ContextDepotApplicationException error)
            when (error.ErrorCode == ContextDepot.Application.Shared.Exceptions.ApplicationErrorCodes.WorkspaceParentNotFound ||
                  error.ErrorCode == ContextDepot.Application.Shared.Exceptions.ApplicationErrorCodes.WorkspaceConcurrencyConflict)
        {
            return new(null, error.ErrorCode == ContextDepot.Application.Shared.Exceptions.ApplicationErrorCodes.WorkspaceParentNotFound
                ? WorkspaceUpsertPersistenceOutcome.ParentNotFound : WorkspaceUpsertPersistenceOutcome.ConcurrencyConflict);
        }
    }
}
