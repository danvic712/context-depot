using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ContextDepot.Application.Contexts.Contracts;
using ContextDepot.Application.Contexts.Dtos;
using ContextDepot.Application.Contexts;
using ContextDepot.Application.Documents;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Domain.Contexts.Enums;
using ContextDepot.Domain.Documents;
using ContextDepot.Domain.Documents.Enums;
using ContextDepot.Domain.Reviews;
using ContextDepot.Infrastructure.Markdown;
using ContextDepot.Infrastructure.VectorStore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

namespace ContextDepot.Infrastructure.Repositories;

/// <summary>Transfers ownership in place while respecting workspace-scoped composite foreign keys.</summary>
public sealed class KnowledgeMoveRepository(ContextDepotDbContext db, DocumentWriteCoordinator coordinator,
    FileSystemMarkdownStore store, IOptions<PostgreSqlVectorStoreOptions> options, TimeProvider clock,
    IServiceScopeFactory scopes, ILogger<KnowledgeMoveRepository> logger)
    : IKnowledgeMoveRepository
{
    private static ContextDepotApplicationException Conflict() => new(ApplicationErrorCodes.KnowledgeMoveConflict);

    private async Task<Dictionary<Guid, string>> LockAsync(Guid source, Guid target, CancellationToken ct)
    {
        if (source == target) throw Conflict();
        var spaces = await db.Workspaces.FromSqlInterpolated($"""
            SELECT * FROM public.workspaces WHERE id IN ({source}, {target}) ORDER BY id FOR UPDATE
            """).AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.StoragePath, ct);
        if (spaces.Count != 2) throw new ContextDepotApplicationException(ApplicationErrorCodes.WorkspaceNotFound);
        return spaces;
    }

    /// <inheritdoc />
    public async Task MoveContextAsync(Guid id, KnowledgeMove move, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var item = await db.ContextItems.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new ContextDepotApplicationException(ApplicationErrorCodes.ContextNotFound);
        var source = item.WorkspaceId;
        var target = move.WorkspaceId;
        await LockAsync(source, target, ct);
        KnowledgeMovePolicy.RequireCurrent(source, target, item.Status == ContextStatus.Active, item.UpdatedAt, move.ExpectedUpdatedAt);
        if (await db.ContextItems.AnyAsync(KnowledgeMovePolicy.Conflicts(item, target), ct))
            throw new ContextDepotApplicationException(ApplicationErrorCodes.KnowledgeMoveDuplicate);

        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM public.context_items WHERE id={id} FOR UPDATE", ct);
        await KnowledgeMovePolicy.AdvanceRevisionsAsync(source, target, db.AdvanceKnowledgeRevisionAsync, ct);
        // Never expose source conversations, review snapshots or predecessor links to destination grants.
        await db.ContextCaptureEvidence.Where(x => x.ContextId == id && x.WorkspaceId == source).ExecuteDeleteAsync(ct);
        await db.Set<ReviewIssue>().Where(KnowledgeMovePolicy.RelatedReviews(source, id)).ExecuteDeleteAsync(ct);
        await db.ContextItems.Where(x => x.WorkspaceId == source && x.SupersedesId == id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.SupersedesId, (Guid?)null), ct);
        await KnowledgeVectorDeletion.DeleteContextAsync(db, options.Value.Schema, source, id, tx, ct);
        try
        {
            var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE public.context_items SET workspace_id={target}, supersedes_id=NULL, capture_fingerprint=NULL,
                    updated_at=GREATEST({clock.GetUtcNow()}, updated_at + interval '1 microsecond')
                WHERE id={id} AND workspace_id={source} AND updated_at={move.ExpectedUpdatedAt} AND status='Active'
                """, ct);
            if (changed != 1) throw new ContextDepotApplicationException(ApplicationErrorCodes.KnowledgeMoveSourceChanged);
            await tx.CommitAsync(ct);
        }
        catch (PostgresException e) when (e.SqlState is PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation)
        {
            throw Conflict();
        }
    }

    /// <inheritdoc />
    public async Task MoveDocumentAsync(Guid id, KnowledgeMove move, CancellationToken ct)
    {
        var doc = await db.Documents.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new ContextDepotApplicationException(ApplicationErrorCodes.DocumentNotFound);
        var source = doc.WorkspaceId;
        var target = move.WorkspaceId;
        KnowledgeMovePolicy.RequireCurrent(source, target, doc.Status == DocumentStatus.Active, doc.UpdatedAt, move.ExpectedUpdatedAt);

        var keys = new[] { source, target }.SelectMany(x => new[] {
            DocumentWriteCoordinator.WorkspaceKey(x), x + ":" + doc.Path }).Order(StringComparer.Ordinal);
        var leases = new Stack<IAsyncDisposable>();
        try
        {
            foreach (var key in keys) leases.Push(await coordinator.AcquireAsync(key, ct));
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var spaces = await LockAsync(source, target, ct);
            if (await db.Documents.AnyAsync(KnowledgeMovePolicy.Occupied(target, doc.Path), ct))
                throw new ContextDepotApplicationException(ApplicationErrorCodes.KnowledgeMoveDestinationOccupied);
            var from = spaces[source] + "/" + doc.Path;
            var to = spaces[target] + "/" + doc.Path;
            var markdown = await store.GetAsync(from, ct);
            if (markdown is null || markdown.ContentHash != move.ContentHash)
                throw new ContextDepotApplicationException(ApplicationErrorCodes.KnowledgeMoveSourceChanged);
            if (markdown.ContentHash != doc.ContentHash)
                throw new ContextDepotApplicationException(ApplicationErrorCodes.KnowledgeMoveSourceOutOfSync);

            // Keep the chunk identities and content, but reinsert under the new composite parent key.
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM public.documents WHERE id={id} FOR UPDATE", ct);
            var chunks = await db.DocumentChunks.AsNoTracking().Where(x => x.DocumentId == id && x.WorkspaceId == source)
                .ToArrayAsync(ct);
            await KnowledgeVectorDeletion.DeleteDocumentAsync(db, options.Value.Schema, source, id, tx, ct);
            await db.DocumentChunks.Where(x => x.DocumentId == id && x.WorkspaceId == source).ExecuteDeleteAsync(ct);
            var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE public.documents SET workspace_id={target},
                    updated_at=GREATEST({clock.GetUtcNow()}, updated_at + interval '1 microsecond')
                WHERE id={id} AND workspace_id={source} AND updated_at={move.ExpectedUpdatedAt} AND status='Active'
                """, ct);
            if (changed != 1) throw new ContextDepotApplicationException(ApplicationErrorCodes.KnowledgeMoveSourceChanged);
            db.DocumentChunks.AddRange(chunks.Select(x => new DocumentChunk(x.Id, id, target, x.Ordinal,
                x.HeadingPath, x.Content, x.ContentHash, x.CreatedAt)));
            await db.SaveChangesAsync(ct);
            await new MarkdownTransfer(store, logger).MoveAsync(id, source, target, from, to, markdown.ContentHash,
                () => tx.CommitAsync(CancellationToken.None), ct, async () =>
                {
                    // Wait for the previous transaction to settle using an independent connection.
                    await using var scope = scopes.CreateAsyncScope();
                    var fresh = scope.ServiceProvider.GetRequiredService<ContextDepotDbContext>();
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    var rows = await fresh.Documents.FromSqlInterpolated(
                        $"SELECT * FROM public.documents WHERE id={id} FOR UPDATE").IgnoreQueryFilters()
                        .AsNoTracking().ToArrayAsync(timeout.Token);
                    var owner = rows.SingleOrDefault();
                    return owner?.Path == doc.Path && owner.ContentHash == markdown.ContentHash ? owner.WorkspaceId : null;
                });
        }
        catch (PostgresException e) when (e.SqlState is PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation)
        {
            throw Conflict();
        }
        finally
        {
            while (leases.TryPop(out var lease)) await lease.DisposeAsync();
        }
    }
}
