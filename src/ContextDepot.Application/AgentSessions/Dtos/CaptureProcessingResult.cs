using ContextDepot.Application.AgentSessions.Enums;

namespace ContextDepot.Application.AgentSessions.Dtos;

public sealed record CaptureProcessingResult(SessionCaptureDisposition Disposition, string? ResultCode = null,
    string? LastErrorCode = null, DateTimeOffset? NotBefore = null)
{
    /// <summary>True only after this worker atomically committed knowledge and completed both events.</summary>
    public bool Committed { get; init; }
}
