namespace ContextDepot.Application.AgentSessions.Dtos;

/// <summary>A routing attempt with the persisted resolver version that governs retries and creation.</summary>
public sealed record RouteLease(RouteLocator Locator, Guid LeaseToken, DateTimeOffset LeaseUntil,
    DateTimeOffset ExpiresAt, string UserContent, string UserContentHash,
    string? EncryptedRoutingVector = null, string? RoutingVectorHash = null,
    string? RoutingEmbeddingFingerprint = null, string? AssistantContent = null, string? EncryptedProgress = null,
    string? ResolverVersion = null, bool ExistingOnly = false);
