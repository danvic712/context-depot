using ContextDepot.Application.Documents.Contracts;
using ContextDepot.Application.Documents.Dtos;
using ContextDepot.Application.Documents.Enums;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Application.Shared.Runtime.Contracts;
using ContextDepot.Application.Shared.Safety.Contracts;
using ContextDepot.Application.Shared.Safety.Dtos;
using ContextDepot.Application.Workspaces.Contracts;
using ContextDepot.Application.Workspaces.Dtos;
using ContextDepot.Domain.Documents;
using ContextDepot.Domain.Documents.Enums;

namespace ContextDepot.Application.Documents;

public sealed class DocumentAppService(
    IWorkspaceAppService workspaceAppService,
    IDocumentRepository repository,
    IMarkdownStore markdownStore,
    HeadingAwareMarkdownChunker chunker,
    DocumentWriteCoordinator coordinator,
    ISourceSafetyService sourceSafety,
    IIdGenerator idGenerator,
    TimeProvider timeProvider) : IDocumentAppService
{
    private readonly CanonicalDocumentIndexer indexer = new(repository, markdownStore, chunker, sourceSafety, idGenerator, timeProvider);
    private readonly DocumentLinkValidator linkValidator = new(repository, markdownStore);

    public async Task<DocumentModel> UpsertAsync(UpsertDocumentCommand command, CancellationToken cancellationToken)
    {
        var workspace = await workspaceAppService.ResolveAsync(command.Workspace, cancellationToken)
            ?? throw new ContextDepotApplicationException(ApplicationErrorCodes.WorkspaceNotFound);
        var normalizedPath = DocumentPath.Normalize(command.Path);
        if (string.IsNullOrWhiteSpace(command.Title))
        {
            throw new ContextDepotApplicationException(ApplicationErrorCodes.InvalidDocumentTitle);
        }

        sourceSafety.EnsureSafe(workspace.Path);
        sourceSafety.EnsureSafe(normalizedPath);
        sourceSafety.EnsureSafe(command.Content);
        sourceSafety.EnsureSafe(command.Title);
        var relativePath = workspace.StoragePath + "/" + normalizedPath;
        var incomingHash = DocumentContentHasher.Compute(command.Content);
        await using var workspaceLock = await coordinator.AcquireAsync(DocumentWriteCoordinator.WorkspaceKey(workspace.Id), cancellationToken);
        if (!await repository.WorkspaceExistsAsync(workspace.Id, cancellationToken))
            throw new ContextDepotApplicationException(ApplicationErrorCodes.WorkspaceNotFound);
        await using var writeLock = await coordinator.AcquireAsync(workspace.Id + ":" + normalizedPath, cancellationToken);

        // Re-read both stores after acquiring the per-document lock. This prevents a stale
        // pre-lock read from overwriting a concurrent writer's canonical content.
        MarkdownDocument? currentFile;
        try
        {
            currentFile = await indexer.ReadAsync(workspace.StoragePath, normalizedPath, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new ContextDepotApplicationException(ApplicationErrorCodes.MarkdownRootUnavailable);
        }
        var document = await repository.GetByPathAsync(workspace.Id, normalizedPath, cancellationToken);
        var currentHash = currentFile?.ContentHash ?? document?.ContentHash;
        if (document is not null && currentHash is not null &&
            !string.Equals(currentHash, incomingHash, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(currentHash, command.ExpectedContentHash, StringComparison.OrdinalIgnoreCase))
        {
            throw new ContextDepotApplicationException(ApplicationErrorCodes.DocumentConflict);
        }

        var links = await linkValidator.ValidateAsync(workspace.Id, workspace.StoragePath, normalizedPath,
            command.Content, cancellationToken);
        if (!links.IsValid) throw new DocumentLinkValidationException(links.Errors);

        var now = timeProvider.GetUtcNow();
        if (currentFile is not null && document is { Status: DocumentStatus.Active, IndexStatus: DocumentIndexStatus.Indexed } &&
            string.Equals(currentFile.ContentHash, incomingHash, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(document.IndexedContentHash, incomingHash, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(document.Title, command.Title.Trim(), StringComparison.Ordinal))
        {
            return ToModel(document, workspace.Path) with { LinkValidation = links };
        }

        if (document is not null)
        {
            await repository.MarkIndexPendingAsync(workspace.Id, normalizedPath, now, cancellationToken);
        }

        if (currentFile is null || !string.Equals(currentHash, incomingHash, StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                await markdownStore.WriteAtomicAsync(relativePath, command.Content, cancellationToken);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                throw new ContextDepotApplicationException(ApplicationErrorCodes.DocumentWriteFailed);
            }
        }

        MarkdownDocument? canonical;
        try
        {
            canonical = await indexer.ReadAsync(workspace.StoragePath, normalizedPath, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new ContextDepotApplicationException(ApplicationErrorCodes.DocumentWriteFailed);
        }

        if (canonical is null)
        {
            throw new ContextDepotApplicationException(ApplicationErrorCodes.DocumentWriteFailed);
        }
        var result = await indexer.ReconcileAsync(new CanonicalDocumentSource(
            document?.Id ?? idGenerator.NewId(),
            workspace.Id,
            workspace.Path,
            normalizedPath,
            command.Title.Trim(),
            canonical), cancellationToken);
        return ToModel(result.Document, workspace.Path) with { LinkValidation = links };
    }

    public async Task<DocumentContentModel?> GetAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var document = await repository.GetByIdAsync(documentId, cancellationToken);
        if (document is null)
        {
            return null;
        }

        var workspace = await workspaceAppService.GetAsync(document.WorkspaceId, cancellationToken);
        if (workspace is null)
        {
            return null;
        }

        var markdown = await markdownStore.GetAsync(workspace.StoragePath + "/" + document.Path, cancellationToken);
        if (markdown is null)
        {
            return null;
        }

        // Re-read target state on explicit document_get, including unchanged-source retries.
        var links = await linkValidator.ValidateAsync(workspace.Id, workspace.StoragePath,
            document.Path, markdown.Content, cancellationToken);
        var model = ToModel(document, workspace.Path) with { LinkValidation = links };
        return new DocumentContentModel(model, markdown.Content, markdown.ContentHash);
    }

    public async Task<Guid> ResolveLinkAsync(Guid sourceId, string path, CancellationToken cancellationToken, Guid? workspaceId = null)
    {
        var source = await repository.GetByIdAsync(sourceId, cancellationToken);
        if (source is null || source.Status != DocumentStatus.Active ||
            (workspaceId is not null && source.WorkspaceId != workspaceId))
            throw new ContextDepotApplicationException(ApplicationErrorCodes.DocumentNotFound);

        var workspace = await workspaceAppService.GetAsync(source.WorkspaceId, cancellationToken);
        if (workspace is null)
            throw new ContextDepotApplicationException(ApplicationErrorCodes.DocumentNotFound);

        var targetPath = DocumentPath.ResolveLink(source.Path, path);
        var target = await repository.GetByPathAsync(workspace.Id, targetPath, cancellationToken);
        if (target is null || target.Status != DocumentStatus.Active)
            throw new ContextDepotApplicationException(ApplicationErrorCodes.DocumentNotFound);
        return target.Id;
    }

    public async Task ArchiveAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var document = await repository.GetByIdAsync(documentId, cancellationToken)
            ?? throw new ContextDepotApplicationException(ApplicationErrorCodes.DocumentNotFound);
        var workspace = await workspaceAppService.GetAsync(document.WorkspaceId, cancellationToken)
            ?? throw new ContextDepotApplicationException(ApplicationErrorCodes.WorkspaceNotFound);
        await using var writeLock = await coordinator.AcquireAsync(workspace.Id + ":" + document.Path, cancellationToken);
        var current = await repository.GetByIdAsync(documentId, cancellationToken)
            ?? throw new ContextDepotApplicationException(ApplicationErrorCodes.DocumentNotFound);
        if (current.WorkspaceId != workspace.Id || current.Path != document.Path)
            throw new ContextDepotApplicationException(ApplicationErrorCodes.DocumentConflict);
        var result = await repository.ArchiveAsync(documentId, workspace.Id, document.Path,
            timeProvider.GetUtcNow(), cancellationToken);
        if (result.Outcome == DocumentArchivePersistenceOutcome.NotFound)
        {
            throw new ContextDepotApplicationException(ApplicationErrorCodes.DocumentNotFound);
        }
    }

    private static DocumentModel ToModel(Document document, string workspacePath) => new(
        document.Id,
        document.WorkspaceId,
        workspacePath,
        document.Path,
        document.Title,
        document.ContentHash,
        document.IndexedContentHash,
        document.Status,
        document.IndexStatus,
        document.CreatedAt,
        document.UpdatedAt,
        document.Chunks.OrderBy(x => x.Ordinal).Select(x => new DocumentChunkModel(x.Id, x.Ordinal, x.HeadingPath, x.Content, x.ContentHash)).ToArray());

}
