using ContextDepot.Application.Contexts.Contracts;
using ContextDepot.Application.Contexts.Dtos;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Application.Shared.Runtime;
using ContextDepot.Application.Shared.Runtime.Contracts;

namespace ContextDepot.Application.Contexts;

/// <summary>Restricts workspace transfers to the trusted management UI.</summary>
public sealed class KnowledgeMoveService(IWorkspaceAccessContext access, IKnowledgeMoveRepository repository)
{
    /// <summary>Validate the reader snapshot before changing access to the resource.</summary>
    public Task MoveAsync(Guid id, KnowledgeMove move, bool document, CancellationToken ct)
    {
        ManagementAccess.RequireManagement(access);
        if (id == Guid.Empty || move.WorkspaceId == Guid.Empty || move.ExpectedUpdatedAt == default ||
            (document ? string.IsNullOrWhiteSpace(move.ContentHash) : !move.ConfirmCleanup))
            throw new ContextDepotApplicationException(ApplicationErrorCodes.InvalidResourceQuery);
        return document ? repository.MoveDocumentAsync(id, move, ct) : repository.MoveContextAsync(id, move, ct);
    }
}
