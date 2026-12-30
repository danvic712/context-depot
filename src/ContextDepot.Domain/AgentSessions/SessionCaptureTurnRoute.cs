namespace ContextDepot.Domain.AgentSessions;

public sealed class SessionCaptureTurnRoute
{
    /// <summary>Admission-bound limit for recovering an ordinary routing abstention.</summary>
    public DateTimeOffset? ConfirmationUntil { get; set; }
    /// <summary>First routing decision, preserved through promotion.</summary>
    public string? InitialRouting { get; set; }
    /// <summary>Last accepted recovery request, for bounded idempotency.</summary>
    public Guid? RecoveryRequest { get; set; }
    /// <summary>How a manual action or authenticated host determined the workspace.</summary>
    public string? RecoveryAction { get; set; }
    /// <summary>Last project metadata considered by routing.</summary>
    public string? ProjectRevision { get; set; }
    /// <summary>Opaque host project identity. Never stores a checkout path or remote.</summary>
    public string? HostProject { get; set; }
    /// <summary>Authenticated branch and content revision of this immutable delivery.</summary>
    public string? HostRevision { get; set; }
    /// <summary>Direct parent selected at admission. Not a source of knowledge evidence.</summary>
    public Guid? HostParentId { get; set; }
    public Guid Id { get; set; }
    public Guid AccessKeyId { get; set; }
    public string Agent { get; set; } = string.Empty;
    public string ClientSessionId { get; set; } = string.Empty;
    public string TurnId { get; set; } = string.Empty;
    public Guid? WorkspaceId { get; set; }
    public string State { get; set; } = string.Empty;
    public string? ResultCode { get; set; }
    public string? LastErrorCode { get; set; }
    public string? ResolverVersion { get; set; }
    public int AttemptCount { get; set; }
    public int ProviderCallCount { get; set; }
    public DateTimeOffset? LastProviderCallAt { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public Guid? LeaseToken { get; set; }
    public DateTimeOffset? LeaseUntil { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public DateTimeOffset? PromotedAt { get; set; }
    public DateTimeOffset? LastAttemptAt { get; set; }
    public string? EncryptedRoutingVector { get; set; }
    public string? RoutingVectorHash { get; set; }
    public string? RoutingEmbeddingFingerprint { get; set; }
    public string? EncryptedExtractionPlan { get; set; }
    public string? ExtractionPlanHash { get; set; }
    public string? ProcessingStage { get; set; }
    public int VerificationAttemptCount { get; set; }
    public string? EncryptedProgress { get; set; }
    public string? ExtractionReason { get; set; }
    public int ExtractionAttemptCount { get; set; }
    public int PersistenceAttemptCount { get; set; }
}
