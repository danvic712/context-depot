using Microsoft.Extensions.Configuration;

namespace ContextDepot.Application.AgentSessions;

public sealed class SessionCaptureOptions
{
    public bool Enabled { get; set; }
    /// <summary>Permit on-demand candidate evidence when review access is also enabled.</summary>
    public bool AllowActivityEvidence { get; set; }
    /// <summary>Opt in to bounded recovery of missing context vectors during capture.</summary>
    public bool EnableVectorGapRecovery { get; set; }
    /// <summary>Allow meaningful short statements to reach mandatory verification.</summary>
    public bool EnableShortSummaries { get; set; }
    /// <summary>Let verification establish commitment without a fixed phrase.</summary>
    public bool EnableDecisionReview { get; set; }
    /// <summary>Recover unique complete sentences from minor quote differences.</summary>
    public bool EnableQuoteRecovery { get; set; }
    /// <summary>Ask for source sentence indices instead of copied quotes.</summary>
    public bool EnableEvidenceIds { get; set; }
    /// <summary>Compare explicit UI language and index rebuild schedules separately.</summary>
    public bool EnableIndependentAttributes { get; set; }
    /// <summary>Enable strict single-subject inline routing to existing workspaces only.</summary>
    public bool EnableInlineProjectRouting { get; set; }

    /// <summary>Keep complete, protected pairs available for workspace confirmation.</summary>
    public bool EnableWorkspaceRecovery { get; set; }
    /// <summary>Maximum wait from admission, capped by the original retention deadline.</summary>
    public int WorkspaceRecoveryHours { get; set; } = 24;

    public int MaxAttempts { get; set; } = 3;
    public int RetentionHours { get; set; } = 24;
    public int MaxCallsPerHour { get; set; } = 30;
    public int MaxPendingEventsPerKey { get; set; } = 200;
    public int ExtractionTimeoutSeconds { get; set; } = 60;
    public int RoutingMaxAttempts { get; set; } = 3;
    public int RoutingTimeoutSeconds { get; set; } = 15;
    public int RoutingLeaseSeconds { get; set; } = 45;
    public int RoutingCandidateLimit { get; set; } = 12;
    public int RoutingMetadataScanLimit { get; set; } = 512;
    public int RoutingSemanticTopK { get; set; } = 128;
    public double RoutingMinSemanticSimilarity { get; set; } = 0.82;
    public int RoutingMaxOutputTokens { get; set; } = 512;
    public int MaxRoutingResponseChars { get; set; } = 8192;
    public int MaxEvidenceFragmentsPerCandidate { get; set; } = 3;
    public int MaxEvidenceCharsPerCandidate { get; set; } = 2000;
    public int ExtractionPlanMaxChars { get; set; } = 32768;
    public int PersistenceMaxAttempts { get; set; } = 3;
    public const int MaxContentLength = 20_000;
    public const int MaxCandidates = 3;

    // Preserve existing deployment knobs only. New feature settings come from the database snapshot.
    internal void BindLegacySettings(IConfiguration section)
    {
        MaxAttempts = section.GetValue(nameof(MaxAttempts), MaxAttempts);
        RetentionHours = section.GetValue(nameof(RetentionHours), RetentionHours);
        MaxCallsPerHour = section.GetValue(nameof(MaxCallsPerHour), MaxCallsPerHour);
        MaxPendingEventsPerKey = section.GetValue(nameof(MaxPendingEventsPerKey), MaxPendingEventsPerKey);
        ExtractionTimeoutSeconds = section.GetValue(nameof(ExtractionTimeoutSeconds), ExtractionTimeoutSeconds);
        RoutingMaxAttempts = section.GetValue(nameof(RoutingMaxAttempts), RoutingMaxAttempts);
        RoutingTimeoutSeconds = section.GetValue(nameof(RoutingTimeoutSeconds), RoutingTimeoutSeconds);
        RoutingLeaseSeconds = section.GetValue(nameof(RoutingLeaseSeconds), RoutingLeaseSeconds);
        RoutingCandidateLimit = section.GetValue(nameof(RoutingCandidateLimit), RoutingCandidateLimit);
        RoutingMetadataScanLimit = section.GetValue(nameof(RoutingMetadataScanLimit), RoutingMetadataScanLimit);
        RoutingSemanticTopK = section.GetValue(nameof(RoutingSemanticTopK), RoutingSemanticTopK);
        RoutingMinSemanticSimilarity = section.GetValue(nameof(RoutingMinSemanticSimilarity), RoutingMinSemanticSimilarity);
        RoutingMaxOutputTokens = section.GetValue(nameof(RoutingMaxOutputTokens), RoutingMaxOutputTokens);
        MaxRoutingResponseChars = section.GetValue(nameof(MaxRoutingResponseChars), MaxRoutingResponseChars);
        MaxEvidenceFragmentsPerCandidate = section.GetValue(nameof(MaxEvidenceFragmentsPerCandidate), MaxEvidenceFragmentsPerCandidate);
        MaxEvidenceCharsPerCandidate = section.GetValue(nameof(MaxEvidenceCharsPerCandidate), MaxEvidenceCharsPerCandidate);
        ExtractionPlanMaxChars = section.GetValue(nameof(ExtractionPlanMaxChars), ExtractionPlanMaxChars);
        PersistenceMaxAttempts = section.GetValue(nameof(PersistenceMaxAttempts), PersistenceMaxAttempts);
    }
}
