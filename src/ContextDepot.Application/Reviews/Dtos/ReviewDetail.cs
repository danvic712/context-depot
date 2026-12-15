using System.ComponentModel;

namespace ContextDepot.Application.Reviews.Dtos;

/// <summary>Trusted management contract for detail data. Identifiers are scoped to the authorized workspace.</summary>
public sealed record ReviewDetail(
    [property: Description("Current issue metadata without protected excerpts.")]
    ReviewRow Issue,
    [property: Description("Issue category or reason an action cannot be used.")]
    string Reason,
    [property: Description("Authorized versions and their match reasons.")]
    ReviewRecord[] Targets,
    [property: Description("Time-limited source material permitted by the current access check.")]
    ReviewEvidence Evidence,
    [property: Description("Server-calculated decisions with disabled reasons.")]
    ReviewOption[] AllowedActions,
    [property: Description("Previous decisions in reverse chronological order.")]
    ReviewResult[] History,
    [property: Description("Comparison coverage: complete, truncated, or unavailable.")]
    string ComparisonStatus,
    [property: Description("A write requires a fresh selection proof and explicit confirmation.")]
    bool RequiresTargetConfirmation,
    [property: Description("sameTurn, existingKnowledge or unknown for capture conflicts.")]
    string? ConflictOrigin,
    [property: Description("Reason an unresolved issue was invalidated.")]
    string? ObsoleteReason,
    [property: Description("Short-lived selection proof from the latest authorized detail.")]
    string? TargetToken,
    [property: Description("UTC server time used to calculate the remaining display lease.")]
    DateTimeOffset ServerNow,
    [property: Description("UTC display deadline. Hide evidence until reauthorized after this instant.")]
    DateTimeOffset? AccessValidUntil)
{
    /// <summary>Display only the verified original and the single authorized proposed timeout.</summary>
    [Description("Current and proposed request timeout, subject to the evidence display deadline.")]
    public string? TimeoutChange
    {
        get
        {
            if (Issue.Source != "capture" || RequiresTargetConfirmation ||
                Targets is not [{ MatchReason: "capture", RetrievalEligible: true } original] ||
                Evidence is not { State: "available", Candidates: [var candidate] } ||
                !AllowedActions.Any(x => x.Name == "adopt" && x.Enabled) ||
                Retrieval.RequestTimeout.Parse(original.Content) is not { } before ||
                Retrieval.RequestTimeout.Parse(candidate.Summary) is not { } after ||
                before.Subject != after.Subject || before.Environment != after.Environment ||
                before.Milliseconds == after.Milliseconds) return null;
            static string Format(long ms) => ms % 1000 == 0 ? $"{ms / 1000} s" : $"{ms} ms";
            return $"{before.Subject} · {before.Environment} · {Format(before.Milliseconds)} → {Format(after.Milliseconds)}";
        }
    }
}
