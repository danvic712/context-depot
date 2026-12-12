namespace ContextDepot.Application.AgentSessions.Dtos;

public sealed record CaptureWorkLease(Guid KeyId, string OwnerKind, Guid OwnerId, Guid LeaseToken, bool ContinuingVerification = false,
    string? PlanHash = null);
