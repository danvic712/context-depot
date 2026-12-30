using System.ComponentModel;
using ContextDepot.Application.AgentSessions.Dtos;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>The public status of a turn and its confirmed candidate outcomes.</summary>
/// <param name="Status">The turn status. In progress values are waitingUser, waitingAssistant, awaitingWorkspace, retry, routing, handoff, processing and queued. Final values are created, reuseOnly, reuseWithExclusions, noneAccepted, protected, expired, incomplete, noMatch, ambiguous, noEligible, empty, failed, unknown, disabledAtAdmission and skippedAtAdmission.</param>
/// <param name="Reason">The reason shared by all candidates or a public failure code. See individual candidates when omitted.</param>
/// <param name="CompletedAt">The recorded completion time in UTC. Omitted when unknown.</param>
/// <param name="CreatedCount">The number of knowledge entries created. Zero confirms none were created. Omitted when unknown.</param>
/// <param name="ReusedCount">The number of knowledge entries reused. Zero confirms none were reused. Omitted when unknown.</param>
/// <param name="Candidates">The decisions and reasons for up to three committed candidates in their original order.</param>
public sealed record CaptureConclusion(
    [property: Description("The turn status. In progress values are waitingUser, waitingAssistant, awaitingWorkspace, retry, routing, handoff, processing and queued. Final values are created, reuseOnly, reuseWithExclusions, noneAccepted, protected, expired, incomplete, noMatch, ambiguous, noEligible, empty, failed, unknown, disabledAtAdmission and skippedAtAdmission.")] string Status,
    [property: Description("The reason shared by all candidates or a public failure code. See individual candidates when omitted.")] string? Reason = null,
    [property: Description("The recorded completion time in UTC. Omitted when unknown.")] DateTimeOffset? CompletedAt = null,
    [property: Description("The number of knowledge entries created. Zero confirms none were created. Omitted when unknown.")] int? CreatedCount = null,
    [property: Description("The number of knowledge entries reused. Zero confirms none were reused. Omitted when unknown.")] int? ReusedCount = null,
    [property: Description("The decisions and reasons for up to three committed candidates in their original order.")] CaptureCandidateResult[]? Candidates = null);
