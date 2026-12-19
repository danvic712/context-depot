using ContextDepot.Application.Documents.Dtos;
using ContextDepot.Domain.Documents;

namespace ContextDepot.Application.Documents.Contracts;

public interface IDocumentRepository
{
    /// <summary>Checks the live workspace after waiting for a concurrent subtree deletion.</summary>
    Task<bool> WorkspaceExistsAsync(Guid workspaceId, CancellationToken cancellationToken);

    Task<Document?> GetByIdAsync(Guid documentId, CancellationToken cancellationToken);

    Task<Document?> GetByPathAsync(Guid workspaceId, string normalizedPath, CancellationToken cancellationToken);

    Task MarkIndexPendingAsync(Guid workspaceId, string normalizedPath, DateTimeOffset now, CancellationToken cancellationToken);

    Task<DocumentReconcilePersistenceResult> ReconcileIndexAsync(DocumentIndexWrite write, CancellationToken cancellationToken);

    Task<DocumentArchivePersistenceResult> ArchiveAsync(Guid documentId, Guid workspaceId, string path, DateTimeOffset now, CancellationToken cancellationToken);
}
