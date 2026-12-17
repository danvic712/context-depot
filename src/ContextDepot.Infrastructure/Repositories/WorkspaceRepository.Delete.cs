using System.Data;
using ContextDepot.Application.Documents;
using System.Security.Cryptography;
using System.Text.Json;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Application.Workspaces.Dtos;
using ContextDepot.Domain.Reviews;
using ContextDepot.Infrastructure.Markdown;
using ContextDepot.Infrastructure.VectorStore;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ContextDepot.Infrastructure.Repositories;

public sealed partial class WorkspaceRepository
{
    /// <summary>
    /// Upper bound for each deletion command. Subtree deletes touch every nested table, so the default 30 s is too short.
    /// </summary>
    private static readonly TimeSpan DeletionCommandTimeout = TimeSpan.FromMinutes(5);

    private sealed record DocumentFile(Guid WorkspaceId, Guid Id, string Path, string StoragePath, DateTimeOffset UpdatedAt);
    private sealed record DeletionScope(WorkspaceDeletionPreview Preview, Guid[] Ids, WorkspaceFileRemoval.Source[] Sources);

    /// <summary>
    /// Fingerprints subtree membership, knowledge revisions and canonical bytes, excluding retained activity history.
    /// </summary>
    private async Task<DeletionScope> LoadDeletionScopeAsync(Guid workspaceId, CancellationToken token)
    {
        var tree = await topologyProvider.ReadAsync(token);
        if (!tree.Topology.TryGetPath(workspaceId, out var path))
            throw new ContextDepotApplicationException(ApplicationErrorCodes.WorkspaceNotFound);
        var scope = tree.Topology.AccessibleDescendants(workspaceId, _ => true).Append(workspaceId).ToHashSet();
        var spaces = tree.Workspaces.Where(x => scope.Contains(x.Id)).OrderBy(x => x.Id)
            .Select(x => new { x.Id, Path = tree.Topology.Paths[x.Id], x.UpdatedAt }).ToArray();
        var ids = spaces.Select(x => x.Id).ToArray();
        var contexts = await db.ContextItems.Where(x => ids.Contains(x.WorkspaceId)).OrderBy(x => x.Id)
            .Select(x => new { x.Id, x.WorkspaceId, x.UpdatedAt }).ToArrayAsync(token);
        var documents = await db.Documents.Where(x => ids.Contains(x.WorkspaceId)).OrderBy(x => x.Id)
            .Select(x => new DocumentFile(x.WorkspaceId, x.Id, x.Path, x.Workspace!.StoragePath, x.UpdatedAt)).ToArrayAsync(token);
        var sessions = await db.AgentSessions.Where(x => ids.Contains(x.WorkspaceId)).OrderBy(x => x.Id)
            .Select(x => x.Id).ToArrayAsync(token);
        var captureEvents = await db.SessionCaptureEvents.Where(x => ids.Contains(x.WorkspaceId)).OrderBy(x => x.Id)
            .Select(x => x.Id).ToArrayAsync(token);
        var routes = db.SessionCaptureTurnRoutes.Where(x => x.WorkspaceId.HasValue && ids.Contains(x.WorkspaceId.Value));
        var routeIds = await routes.OrderBy(x => x.Id).Select(x => x.Id).ToArrayAsync(token);
        var inbox = await db.SessionCaptureInboxEvents.Where(x => routes.Any(r => r.Id == x.TurnRouteId))
            .OrderBy(x => x.Id).Select(x => x.Id).ToArrayAsync(token);
        var evidence = await db.ContextCaptureEvidence.Where(x => ids.Contains(x.WorkspaceId))
            .OrderBy(x => x.ContextId).ThenBy(x => x.CandidateIndex)
            .Select(x => new { x.ContextId, x.CandidateIndex }).ToArrayAsync(token);
        var reviews = await db.Set<ReviewIssue>().Where(x => ids.Contains(x.WorkspaceId)).OrderBy(x => x.Id)
            .Select(x => x.Id).ToArrayAsync(token);
        var grants = await db.WorkspaceAccessGrants.Where(x => ids.Contains(x.WorkspaceId))
            .OrderBy(x => x.WorkspaceId).ThenBy(x => x.AccessKeyId)
            .Select(x => new { x.WorkspaceId, x.AccessKeyId }).ToArrayAsync(token);
        var bindings = await db.WorkspaceSubjectBindings.Where(x => ids.Contains(x.WorkspaceId)).OrderBy(x => x.Id)
            .Select(x => x.Id).ToArrayAsync(token);
        var files = new WorkspaceFileRemoval(markdown);
        var sources = new WorkspaceFileRemoval.Source[documents.Length];
        for (var i = 0; i < documents.Length; i++)
            sources[i] = await files.InspectAsync(documents[i].StoragePath + "/" + documents[i].Path, token);
        var fingerprint = new { spaces, contexts, documents, sources, sessions, captureEvents, routeIds, inbox, evidence, reviews, grants, bindings };
        var revision = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(fingerprint)));
        return new(new(path, ids.Length - 1, contexts.Length, documents.Length, revision), ids, sources);
    }

    /// <inheritdoc />
    public async Task<WorkspaceDeletionPreview> PreviewDeletionAsync(Guid workspaceId, CancellationToken cancellationToken) =>
        (await LoadDeletionScopeAsync(workspaceId, cancellationToken)).Preview;

    /// <inheritdoc />
    public async Task<string[]> ListDocumentWriteKeysAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        var tree = await topologyProvider.ReadAsync(cancellationToken);
        if (!tree.Topology.TryGetPath(workspaceId, out _))
            throw new ContextDepotApplicationException(ApplicationErrorCodes.WorkspaceNotFound);
        var ids = tree.Topology.AccessibleDescendants(workspaceId, _ => true).Append(workspaceId).ToArray();
        var paths = await db.Documents.Where(x => ids.Contains(x.WorkspaceId))
            .Select(x => new { x.WorkspaceId, x.Path }).ToArrayAsync(cancellationToken);
        return ids.Select(DocumentWriteCoordinator.WorkspaceKey).Concat(paths.Select(x => x.WorkspaceId + ":" + x.Path))
            .Distinct().Order(StringComparer.Ordinal).ToArray();
    }

    /// <inheritdoc />
    public async Task DeleteAsync(Guid workspaceId, string revision, CancellationToken cancellationToken)
    {
        db.Database.SetCommandTimeout(DeletionCommandTimeout);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        try
        {
            var scope = await LoadDeletionScopeAsync(workspaceId, cancellationToken);
            if (scope.Preview.Revision != revision)
                throw new ContextDepotApplicationException(ApplicationErrorCodes.WorkspaceConcurrencyConflict);
            await RemoveOwnedRowsAsync(scope.Ids, cancellationToken);
            await KnowledgeVectorDeletion.DeleteWorkspacesAsync(db, vectorOptions.Value.Schema, scope.Ids, transaction,
                DeletionCommandTimeout, cancellationToken);
            var files = new WorkspaceFileRemoval(markdown);
            var staged = scope.Sources.Length == 0 ? null :
                await files.StageAsync(workspaceId, scope.Sources, cancellationToken);
            try
            {
                await transaction.CommitAsync(CancellationToken.None);
            }
            catch
            {
                // A lost acknowledgement can also mean success. Leave the manifest for startup if unavailable.
                await transaction.DisposeAsync();
                if (staged is not null)
                {
                    var exists = await db.Workspaces.IgnoreQueryFilters().AnyAsync(x => x.Id == workspaceId, CancellationToken.None);
                    files.Finish(staged, scope.Sources, restore: exists);
                }
                throw;
            }
            if (staged is not null) files.Finish(staged, scope.Sources, restore: false);
            topologyProvider.Invalidate();
        }
        catch (PostgresException error) when (error.SqlState is PostgresErrorCodes.ForeignKeyViolation
            or PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected)
        {
            throw new ContextDepotApplicationException(ApplicationErrorCodes.WorkspaceConcurrencyConflict);
        }
    }

    private async Task RemoveOwnedRowsAsync(Guid[] ids, CancellationToken token)
    {
        var grants = db.WorkspaceAccessGrants.Where(x => ids.Contains(x.WorkspaceId));
        await db.AccessKeys.Where(key => grants.Any(g => g.AccessKeyId == key.Id))
            .ExecuteUpdateAsync(set => set.SetProperty(k => k.AccessVersion, k => k.AccessVersion + 1), token);
        await grants.ExecuteDeleteAsync(token);
        await db.WorkspaceSubjectBindings.Where(x => ids.Contains(x.WorkspaceId)).ExecuteDeleteAsync(token);
        var routes = db.SessionCaptureTurnRoutes.Where(x => x.WorkspaceId.HasValue && ids.Contains(x.WorkspaceId.Value));
        await db.SessionCaptureInboxEvents.Where(x => routes.Any(r => r.Id == x.TurnRouteId)).ExecuteDeleteAsync(token);
        await routes.ExecuteDeleteAsync(token);
        await db.SessionCaptureEvents.Where(x => ids.Contains(x.WorkspaceId)).ExecuteDeleteAsync(token);
        await db.AgentSessions.Where(x => ids.Contains(x.WorkspaceId)).ExecuteDeleteAsync(token);
        await db.Set<ReviewIssue>().Where(x => ids.Contains(x.WorkspaceId)).ExecuteDeleteAsync(token);
        // Keep activity history and its rebuildable daily aggregates together.
        await db.ContextItems.Where(x => ids.Contains(x.WorkspaceId)).ExecuteDeleteAsync(token);
        await db.Documents.Where(x => ids.Contains(x.WorkspaceId)).ExecuteDeleteAsync(token);
        if (await db.Workspaces.Where(x => ids.Contains(x.Id)).ExecuteDeleteAsync(token) != ids.Length)
            throw new ContextDepotApplicationException(ApplicationErrorCodes.WorkspaceConcurrencyConflict);
    }
}
