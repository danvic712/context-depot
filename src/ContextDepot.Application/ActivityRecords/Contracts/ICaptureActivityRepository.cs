using ContextDepot.Application.ActivityRecords.Dtos;
using ContextDepot.Domain.Telemetry;
namespace ContextDepot.Application.ActivityRecords.Contracts;

/// <summary>Management-only, consistent reads of local call results and retained rounds.</summary>
public interface ICaptureActivityRepository
{
    /// <summary>Check visibility, lock and recover one waiting turn.</summary>
    Task<WorkspaceRecoveryResult> RecoverAsync(WorkspaceRecoveryRequest request, CancellationToken ct);

    /// <summary>Authorize one candidate group and run the operation within its storage transaction.</summary>
    Task<CaptureReviewResponse> InReviewTransactionAsync(CaptureReviewRequest request,
        Func<CaptureReviewSession, Task<CaptureReviewResponse>> operation, CancellationToken ct);

    /// <summary>Read a specific local capture call.</summary>
    Task<CaptureActivityDetail> CallAsync(SpanIdentity identity, CancellationToken ct);
    /// <summary>Resolve dates at the database snapshot and filter visible sessions.</summary>
    Task<CaptureActivityPage<CaptureSessionView>> SessionsAsync(CaptureSessionQuery query, ActivityDateRange dates, CancellationToken ct);
    /// <summary>Resolve a session and recheck its grants.</summary>
    Task<CaptureActivityPage<CaptureTurnView>> TurnsAsync(CaptureTurnsQuery query, CancellationToken ct);
    /// <summary>Resolve one visible round.</summary>
    Task<CaptureActivityDetail> TurnAsync(string reference, CancellationToken ct);
    /// <summary>Reads minimal evidence for one committed candidate.</summary>
    Task<CaptureEvidenceView> CandidateAsync(CaptureCandidateQuery query, CancellationToken ct);
    /// <summary>Reads a related knowledge entry after checking current access.</summary>
    Task<CaptureEvidenceView> RelatedAsync(CaptureRelatedQuery query, CancellationToken ct);
}
