using ContextDepot.Application.IndexRepair.Dtos;

namespace ContextDepot.Application.IndexRepair.Contracts;

public interface IIndexRepairRepository
{
    Task<IReadOnlyList<DocumentIndexRepairCandidate>> FindDocumentIndexRepairCandidatesAsync(
        int limit,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ContextEmbeddingRepairCandidate>> FindContextSourcePageAsync(
        Guid? afterContextId,
        int limit,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Checkpoint current source fingerprints without overwriting concurrent edits.</summary>
    Task SaveCaptureFingerprintsAsync(
        IReadOnlyList<(ContextEmbeddingRepairCandidate Source, string Hash)> inputs,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<DocumentEmbeddingRepairCandidate>> FindDocumentChunkSourcePageAsync(
        Guid? afterDocumentChunkId,
        int limit,
        CancellationToken cancellationToken);

    Task MarkDocumentIndexFailedAsync(
        DocumentIndexRepairCandidate candidate,
        string errorCode,
        CancellationToken cancellationToken);
}
