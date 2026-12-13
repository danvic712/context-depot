using ContextDepot.Application.Contexts.Contracts;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Infrastructure.VectorStore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ContextDepot.Infrastructure.Repositories;

/// <summary>
/// Deletes contexts and every stored vector profile within a single PostgreSQL transaction.
/// </summary>
/// <param name="db">
/// The database context that owns the deletion transaction.
/// </param>
/// <param name="options">
/// The vector-store schema configuration.
/// </param>
public sealed class ContextManagementRepository(ContextDepotDbContext db, IOptions<PostgreSqlVectorStoreOptions> options) : IContextManagementRepository
{
    /// <summary>
    /// Deletes the observed context revision and every vector profile in one database transaction.
    /// </summary>
    /// <param name="contextId">
    /// The context identifier.
    /// </param>
    /// <param name="expectedUpdatedAt">
    /// The exact revision returned by the reader.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels the transaction before commit.
    /// </param>
    /// <returns>
    /// A task whose result is true after deletion commits, or false when the observed revision no longer matches.
    /// </returns>
    /// <remarks>
    /// Successor contexts are preserved while their reference to the deleted context is cleared.
    /// A revision mismatch rolls back all changes, including successor-reference updates.
    /// </remarks>
    /// <exception cref="ContextDepotApplicationException">
    /// The context was not found.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// The operation was canceled before completion.
    /// </exception>
    public async Task<bool> DeleteAsync(Guid contextId, DateTimeOffset expectedUpdatedAt, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var workspaceId = await db.ContextItems.Where(item => item.Id == contextId)
            .Select(item => (Guid?)item.WorkspaceId).SingleOrDefaultAsync(cancellationToken);
        if (workspaceId is null)
            throw new ContextDepotApplicationException(ApplicationErrorCodes.ContextNotFound);
        // Bulk commands bypass SaveChanges. Lock the workspace first and roll back the increment on a stale delete.
        await db.AdvanceKnowledgeRevisionAsync(workspaceId.Value, cancellationToken);
        // Preserve successor records while removing their reference to the deleted history item.
        await db.ContextItems.Where(x => x.SupersedesId == contextId)
            .ExecuteUpdateAsync(x => x.SetProperty(y => y.SupersedesId, (Guid?)null), cancellationToken);
        await db.Set<Domain.Reviews.ReviewIssue>().Where(x => x.WorkspaceId == workspaceId &&
            (x.Targets.Any(t => t.ContextId == contextId) ||
             x.Actions.Any(a => a.TargetId == contextId || a.ResultContextId == contextId))).ExecuteDeleteAsync(cancellationToken);
        var deleted = await db.ContextItems.Where(x => x.Id == contextId && x.UpdatedAt == expectedUpdatedAt)
            .ExecuteDeleteAsync(cancellationToken);
        if (deleted == 0) return false;
        await KnowledgeVectorDeletion.DeleteContextAsync(db, options.Value.Schema, workspaceId.Value, contextId, transaction, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
