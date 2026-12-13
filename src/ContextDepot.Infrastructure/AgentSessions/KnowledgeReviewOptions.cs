namespace ContextDepot.Infrastructure.AgentSessions;

/// <summary>Deployment opt-in for protected capture evidence.</summary>
public sealed class KnowledgeReviewOptions
{
    public bool AllowCaptureEvidence { get; set; }
    public string? FingerprintKey { get; set; }

    internal bool Valid => !AllowCaptureEvidence || FingerprintKey?.Trim().Length >= 32;
}
