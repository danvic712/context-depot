using ContextDepot.Application.Contexts.Dtos;

namespace ContextDepot.Application.Contexts.Contracts;

/// <summary>Moves a single active resource without replacing any destination data.</summary>
public interface IKnowledgeMoveRepository
{
    /// <summary>Move the context and invalidate workspace-bound derivatives.</summary>
    Task MoveContextAsync(Guid id, KnowledgeMove move, CancellationToken ct);
    /// <summary>Move the canonical file together with its database ownership.</summary>
    Task MoveDocumentAsync(Guid id, KnowledgeMove move, CancellationToken ct);
}
