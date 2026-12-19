using ContextDepot.Application.AgentSessions;
using Microsoft.Extensions.Options;
using ContextDepot.Application.IndexRepair.Contracts;
using ContextDepot.Application.IndexRepair.Dtos;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Application.Workspaces;
using ContextDepot.Domain.Documents.Enums;
using Microsoft.EntityFrameworkCore;

namespace ContextDepot.Infrastructure.Repositories;

public sealed class PostgreSqlIndexRepairRepository(
    ContextDepotDbContext db,
    TimeProvider timeProvider,
    Markdown.FileSystemMarkdownStore store,
    IOptionsMonitor<SessionCaptureOptions> capture) : IIndexRepairRepository
{
    private IReadOnlyDictionary<Guid, string>? workspacePaths;
    private sealed record SourceVersion(Guid Id, long Version);

    public async Task<IReadOnlyList<DocumentIndexRepairCandidate>> FindDocumentIndexRepairCandidatesAsync(
        int limit,
        CancellationToken cancellationToken)
    {
        var rows = await RepairQueue(db.Documents.AsNoTracking(), store.QuarantinedPaths, limit)
            .Select(x => new
            {
                x.Id,
                x.WorkspaceId,
                x.Path,
                x.Title,
                StoragePath = x.Workspace!.StoragePath
            })
            .ToListAsync(cancellationToken);
        if (rows.Count == 0) return [];
        var workspacePaths = await GetWorkspacePathsAsync(cancellationToken);
        return rows.Where(row => workspacePaths.ContainsKey(row.WorkspaceId))
            .Select(row => new DocumentIndexRepairCandidate(row.Id, row.WorkspaceId, workspacePaths[row.WorkspaceId],
                row.Path, row.Title, row.StoragePath)).ToArray();
    }

    // Quarantined rows must not consume the bounded repair batch.
    internal static IQueryable<Domain.Documents.Document> RepairQueue(IQueryable<Domain.Documents.Document> documents,
        string[] blocked, int limit)
    {
        if (blocked.Length > 0)
        {
            var paths = blocked.Select(path => path.ToLowerInvariant()).ToArray();
            documents = documents.Where(x => !paths.Contains((x.Workspace!.StoragePath + "/" + x.Path).ToLower()));
        }
        return documents
            .Where(x => x.Status == DocumentStatus.Active &&
                        (x.IndexStatus == DocumentIndexStatus.Pending || x.IndexStatus == DocumentIndexStatus.Failed))
            .OrderBy(x => x.UpdatedAt)
            .ThenBy(x => x.Id)
            .Take(limit);
    }

    public async Task<IReadOnlyList<ContextEmbeddingRepairCandidate>> FindContextSourcePageAsync(
        Guid? afterContextId,
        int limit,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var rows = await ContextPage(db, afterContextId, limit, now, capture.CurrentValue.EnableVectorGapRecovery)
            .ToListAsync(cancellationToken);
        if (rows.Count == 0) return [];
        var paths = await GetWorkspacePathsAsync(cancellationToken);
        return rows.Where(row => paths.ContainsKey(row.WorkspaceId))
            .Select(row => row with { WorkspacePath = paths[row.WorkspaceId] }).ToArray();
    }

    internal static IQueryable<ContextEmbeddingRepairCandidate> ContextPage(
        ContextDepotDbContext db, Guid? afterContextId, int limit, DateTimeOffset now, bool checkpoint)
    {
        var query = db.ContextItems
            .AsNoTracking()
            .WhereRetrievableAt(now);
        if (afterContextId is Guid cursor)
        {
            query = query.Where(x => x.Id.CompareTo(cursor) > 0);
        }

        // Correlate xmin in the same snapshot without making it a concurrency token for normal writes.
        var versions = db.Database.SqlQueryRaw<SourceVersion>(
            """SELECT id AS "Id", xmin::text::bigint AS "Version" FROM public.context_items""");
        return query.OrderBy(x => x.Id).Take(limit)
            .Select(x => new ContextEmbeddingRepairCandidate(x.Id, x.WorkspaceId, string.Empty,
                x.Kind, x.Key, x.Title, x.TagsJson, x.Content,
                checkpoint ? EF.Property<string>(x, "CaptureFingerprint") : null,
                checkpoint ? versions.Where(v => v.Id == x.Id).Select(v => (long?)v.Version).FirstOrDefault() : null));
    }

    /// <inheritdoc />
    public async Task SaveCaptureFingerprintsAsync(
        IReadOnlyList<(ContextEmbeddingRepairCandidate Source, string Hash)> inputs,
        CancellationToken cancellationToken)
    {
        if (!capture.CurrentValue.EnableVectorGapRecovery) return;
        var changes = inputs
            .Where(x => x.Source.SourceVersion.HasValue)
            .Select(x => (x.Source, Fingerprint: x.Source.WorkspacePath + ":" + x.Hash.ToLowerInvariant()))
            .Where(x => x.Source.StoredFingerprint != x.Fingerprint)
            .ToArray();
        if (changes.Length == 0) return;

        // EF ExecuteUpdate cannot assign distinct values per row in a single batch.
        var ids = changes.Select(x => x.Source.ContextItemId).ToArray();
        var versions = changes.Select(x => x.Source.SourceVersion.GetValueOrDefault()).ToArray();
        var fingerprints = changes.Select(x => x.Fingerprint).ToArray();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE public.context_items c SET capture_fingerprint = r.fingerprint
            FROM unnest({ids}::uuid[], {versions}::bigint[], {fingerprints}::text[]) AS r(id, version, fingerprint)
            WHERE c.id=r.id AND c.xmin::text::bigint=r.version
            """, cancellationToken);
    }

    public async Task<IReadOnlyList<DocumentEmbeddingRepairCandidate>> FindDocumentChunkSourcePageAsync(
        Guid? afterDocumentChunkId,
        int limit,
        CancellationToken cancellationToken)
    {
        var query = db.DocumentChunks
            .AsNoTracking()
            .Where(x => x.Document != null &&
                        x.Document.Status == DocumentStatus.Active &&
                        x.Document.IndexStatus == DocumentIndexStatus.Indexed);
        if (afterDocumentChunkId is Guid cursor)
        {
            query = query.Where(x => x.Id.CompareTo(cursor) > 0);
        }

        var rows = await query
            .OrderBy(x => x.Id)
            .Take(limit)
            .Select(x => new
            {
                DocumentChunkId = x.Id,
                x.DocumentId,
                x.WorkspaceId,
                DocumentPath = x.Document!.Path,
                Title = x.Document.Title,
                x.HeadingPath,
                x.Content
            })
            .ToListAsync(cancellationToken);
        if (rows.Count == 0)
        {
            return [];
        }

        var workspacePaths = await GetWorkspacePathsAsync(cancellationToken);
        return rows
            .Where(row => workspacePaths.ContainsKey(row.WorkspaceId))
            .Select(row => new DocumentEmbeddingRepairCandidate(
                row.DocumentChunkId,
                row.DocumentId,
                row.WorkspaceId,
                workspacePaths[row.WorkspaceId],
                row.DocumentPath,
                row.Title,
                row.HeadingPath,
                row.Content))
            .ToArray();
    }

    public async Task MarkDocumentIndexFailedAsync(
        DocumentIndexRepairCandidate candidate,
        string errorCode,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(errorCode))
        {
            throw new ContextDepotApplicationException(ApplicationErrorCodes.InternalError);
        }

        var now = timeProvider.GetUtcNow();
        await db.Documents.Where(x => x.Id == candidate.DocumentId && x.WorkspaceId == candidate.WorkspaceId &&
                x.Path == candidate.Path && x.Status == DocumentStatus.Active && x.IndexStatus != DocumentIndexStatus.Indexed)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.IndexStatus, DocumentIndexStatus.Failed)
                .SetProperty(x => x.LastIndexError, errorCode).SetProperty(x => x.UpdatedAt, now), cancellationToken);
    }

    private async Task<IReadOnlyDictionary<Guid, string>> GetWorkspacePathsAsync(
        CancellationToken cancellationToken)
    {
        if (workspacePaths is { } cachedPaths)
        {
            return cachedPaths;
        }

        var workspaces = await db.Workspaces
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        var paths = WorkspacePath.BuildPaths(workspaces);
        workspacePaths = paths;
        return paths;
    }
}
