using ContextDepot.Application.AgentSessions.Dtos;

namespace ContextDepot.Application.AgentSessions.Contracts;

/// <summary>Checks and commits a versioned turn as a unit, without invoking the legacy per-item writer.</summary>
public interface ICaptureBatch
{
    /// <summary>Return a terminal receipt or a retry without committing partial candidate results.</summary>
    Task<CaptureProcessingResult> ExecuteAsync(CapturedTurn turn,
        IReadOnlyDictionary<int, PreparedCaptureContext> items, CancellationToken cancellationToken);
}
