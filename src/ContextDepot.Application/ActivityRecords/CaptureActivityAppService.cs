using ContextDepot.Application.ActivityRecords.Contracts;
using ContextDepot.Application.ActivityRecords.Dtos;
using ContextDepot.Application.Shared.Runtime;
using ContextDepot.Application.Shared.Runtime.Contracts;
using ContextDepot.Domain.Telemetry;

namespace ContextDepot.Application.ActivityRecords;

/// <summary>Validates capture diagnosis requests before accessing protected management data.</summary>
public sealed class CaptureActivityAppService(ICaptureActivityRepository repository, IWorkspaceAccessContext access)
{
    /// <summary>Reads the conclusion of this invocation independently of live session retention.</summary>
    public Task<CaptureActivityDetail> CallAsync(string traceId, string spanId, CancellationToken ct)
    {
        ManagementAccess.RequireManagement(access);
        return repository.CallAsync(SpanIdentity.Parse(traceId, spanId) ?? throw ActivityDateRange.Invalid("traceId"), ct);
    }

    /// <summary>Applies the same calendar constraints as the activity timeline.</summary>
    public Task<CaptureActivityPage<CaptureSessionView>> SessionsAsync(CaptureSessionQuery query, CancellationToken ct)
    {
        ManagementAccess.RequireManagement(access);
        if (!query.IsValid() || query.AccessKeyId == Guid.Empty ||
            query.Source is not (null or "codex" or "pi" or "thinkrail" or "unknown") ||
            !CaptureResultFilter.IsValid(query.Result))
            throw ActivityDateRange.Invalid("filters");
        var dates = ActivityQueryAppService.ParseDates(query.FromDay, query.ToDay) with { TimeZone = ActivityCalendar.ResolveZone(query.TimeZone) };
        return repository.SessionsAsync(query, dates, ct);
    }

    /// <summary>Shows all visible turns in the selected scope.</summary>
    public Task<CaptureActivityPage<CaptureTurnView>> TurnsAsync(CaptureTurnsQuery query, CancellationToken ct)
    {
        ManagementAccess.RequireManagement(access);
        if (!query.IsValid()) throw ActivityDateRange.Invalid("page");
        return repository.TurnsAsync(query, ct);
    }

    /// <summary>Reads one turn under the current management scope.</summary>
    public Task<CaptureActivityDetail> TurnAsync(CaptureTurnQuery query, CancellationToken ct)
    {
        ManagementAccess.RequireManagement(access);
        return repository.TurnAsync(query.TurnRef, ct);
    }

    /// <summary>Reads minimal evidence for one committed candidate.</summary>
    public Task<CaptureEvidenceView> CandidateAsync(CaptureCandidateQuery query, CancellationToken ct)
    {
        ManagementAccess.RequireManagement(access);
        if (string.IsNullOrWhiteSpace(query.TurnRef) || query.TurnRef.Length > 4096 || query.Index is < 0 or > 2)
            throw ActivityDateRange.Invalid("reference");
        return repository.CandidateAsync(query, ct);
    }

    /// <summary>Reads a related knowledge entry after checking current access.</summary>
    public Task<CaptureEvidenceView> RelatedAsync(CaptureRelatedQuery query, CancellationToken ct)
    {
        ManagementAccess.RequireManagement(access);
        if (string.IsNullOrWhiteSpace(query.TargetRef) || query.TargetRef.Length > 4096)
            throw ActivityDateRange.Invalid("reference");
        return repository.RelatedAsync(query, ct);
    }
}
