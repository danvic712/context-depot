using ContextDepot.Infrastructure.AgentSessions;
using ContextDepot.Infrastructure.Markdown;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Infrastructure.RuntimeConfiguration;
using ContextDepot.Infrastructure.VectorStore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextDepot.Infrastructure;

public sealed class ContextDepotStartupInitializer(
    IServiceScopeFactory scopeFactory,
    DatabaseApplicationSettingsSnapshotLoader applicationSettingsSnapshotLoader,
    InferenceRuntimeSnapshotRefresher inferenceRuntimeSnapshotRefresher,
    ILogger<ContextDepotStartupInitializer> logger)
{
    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await EnsureDatabaseSchemaAsync(cancellationToken);
        await applicationSettingsSnapshotLoader.RefreshAsync(cancellationToken);
        await inferenceRuntimeSnapshotRefresher.RefreshAsync(cancellationToken);
    }

    // Null distinguishes pre-migration rows from content with no searchable tokens.
    private static async Task BackfillCaptureTermsAsync(ContextDepotDbContext db, CancellationToken ct)
    {
        Guid? after = null;
        while (true)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var rows = await db.ContextItems.FromSqlInterpolated($"""
                SELECT * FROM public.context_items WHERE status = 'Active'
                    AND ({after}::uuid IS NULL OR id > {after}::uuid)
                    AND (capture_properties IS NULL OR capture_text IS NULL)
                ORDER BY id LIMIT 128 FOR UPDATE
                """).IgnoreQueryFilters().ToArrayAsync(ct);
            if (rows.Length == 0) return;
            foreach (var row in rows)
            {
                db.Entry(row).Property("CaptureProperties").CurrentValue = CaptureTerms.Properties(row);
                db.Entry(row).Property("CaptureText").CurrentValue = CaptureTerms.Split(row.Content);
            }
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            after = rows[^1].Id;
            db.ChangeTracker.Clear();
        }
    }

    private async Task EnsureDatabaseSchemaAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        try
        {
            var db = scope.ServiceProvider.GetRequiredService<ContextDepotDbContext>();
            await db.Database.MigrateAsync(cancellationToken);
            var store = scope.ServiceProvider.GetRequiredService<FileSystemMarkdownStore>();
            var removal = new WorkspaceFileRemoval(store);
            await removal.RecoverAsync(id => db.Workspaces.IgnoreQueryFilters().AnyAsync(x => x.Id == id, cancellationToken),
                cancellationToken);
            await new MarkdownTransfer(store, logger).RecoverAsync(async (id, from, to) =>
            {
                var doc = await db.Documents.IgnoreQueryFilters().AsNoTracking()
                    .SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
                if (doc is null) return null;
                var paths = await db.Workspaces.IgnoreQueryFilters().Where(x => x.Id == from || x.Id == to)
                    .ToDictionaryAsync(x => x.Id, x => x.StoragePath, cancellationToken);
                return (paths[from] + "/" + doc.Path, paths[to] + "/" + doc.Path, doc.ContentHash, doc.WorkspaceId);
            }, cancellationToken);
            await scope.ServiceProvider.GetRequiredService<ReviewFingerprintKey>()
                .InitializeAsync(db, cancellationToken);
            await BackfillCaptureTermsAsync(db, cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogCritical(exception,
                "{ErrorCode} failed while validating database schema, loading application settings or initializing vector collections.",
                ApplicationErrorCodes.DatabaseMigrationFailed);
            throw;
        }
    }
}
