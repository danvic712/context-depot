using ContextDepot.Application.IndexRepair.Contracts;
using ContextDepot.Application.Embeddings;
using ContextDepot.Application.Embeddings.Dtos;
using ContextDepot.Application.IndexRepair.Dtos;
using ContextDepot.Application.VectorIndex.Contracts;
using ContextDepot.Application.VectorIndex.Dtos;
using Microsoft.Extensions.Logging;

namespace ContextDepot.Application.IndexRepair;

public sealed class VectorIndexRepairer(
    IVectorIndexRepository vectorIndexRepository,
    EmbeddingGeneratorService embeddingGenerator,
    ContextEmbeddingTextBuilder contextTextBuilder,
    DocumentEmbeddingTextBuilder documentTextBuilder,
    ILogger<VectorIndexRepairer> logger)
{
    public async Task<(int Updated, bool Degraded)> RepairContextsAsync(
        IReadOnlyList<ContextEmbeddingRepairCandidate> candidates,
        IIndexRepairRepository repository,
        CancellationToken cancellationToken)
    {
        var inputs = candidates
            .Select(candidate =>
            {
                var text = candidate.BuildInput(contextTextBuilder);
                return (Candidate: candidate, Text: text, Hash: EmbeddingInputHash.Compute(text));
            })
            .ToArray();

        var degraded = false;
        try
        {
            await repository.SaveCaptureFingerprintsAsync(
                inputs.Select(x => (x.Candidate, x.Hash)).ToArray(), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            degraded = true;
            logger.LogWarning(ex, "Capture fingerprint update failed. Continuing vector repair.");
        }

        IReadOnlyDictionary<Guid, string> storedHashes;
        try
        {
            storedHashes = await vectorIndexRepository.GetContextInputHashesAsync(
                inputs.Select(input => input.Candidate.ContextItemId).ToArray(),
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Context vector hash repair was unavailable; the next cycle will retry.");
            return (0, true);
        }

        var stale = inputs
            .Where(input => !storedHashes.TryGetValue(input.Candidate.ContextItemId, out var stored) ||
                            !string.Equals(stored, input.Hash, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (stale.Length == 0)
        {
            return (0, degraded);
        }

        IReadOnlyList<ReadOnlyMemory<float>> vectors;
        try
        {
            vectors = await embeddingGenerator.GenerateAsync(
                stale.Select(input => input.Text).ToArray(),
                cancellationToken);
            var writes = stale.Select((input, index) => new ContextVectorIndexWrite(
                    input.Candidate.ContextItemId,
                    input.Candidate.WorkspaceId,
                    input.Candidate.Kind,
                    input.Hash,
                    vectors[index]))
                .ToArray();
            await vectorIndexRepository.UpsertContextVectorsAsync(writes, cancellationToken);
            return (writes.Length, degraded);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Context vector repair was unavailable; the next cycle will retry.");
            return (0, true);
        }
    }

    public async Task<(int Updated, bool Degraded)> RepairDocumentsAsync(
        IReadOnlyList<DocumentEmbeddingRepairCandidate> candidates,
        CancellationToken cancellationToken)
    {
        var inputs = candidates
            .Select(candidate =>
            {
                var source = new DocumentChunkEmbeddingSource(
                    candidate.WorkspacePath,
                    candidate.DocumentPath,
                    candidate.Title,
                    candidate.HeadingPath,
                    candidate.Content);
                var text = documentTextBuilder.Build(source);
                return (Candidate: candidate, Text: text, Hash: EmbeddingInputHash.Compute(text));
            })
            .ToArray();

        IReadOnlyDictionary<Guid, string> storedHashes;
        try
        {
            storedHashes = await vectorIndexRepository.GetDocumentInputHashesAsync(
                inputs.Select(input => input.Candidate.DocumentChunkId).ToArray(),
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Document vector hash repair was unavailable; the next cycle will retry.");
            return (0, true);
        }

        var stale = inputs
            .Where(input => !storedHashes.TryGetValue(input.Candidate.DocumentChunkId, out var stored) ||
                            !string.Equals(stored, input.Hash, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (stale.Length == 0)
        {
            return (0, false);
        }

        IReadOnlyList<ReadOnlyMemory<float>> vectors;
        try
        {
            vectors = await embeddingGenerator.GenerateAsync(
                stale.Select(input => input.Text).ToArray(),
                cancellationToken);
            var writes = stale.Select((input, index) => new DocumentVectorIndexWrite(
                    input.Candidate.DocumentChunkId,
                    input.Candidate.DocumentId,
                    input.Candidate.WorkspaceId,
                    input.Hash,
                    vectors[index]))
                .ToArray();
            await vectorIndexRepository.UpsertDocumentVectorsAsync(writes, cancellationToken);
            return (writes.Length, false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Document vector repair was unavailable; the next cycle will retry.");
            return (0, true);
        }
    }
}
