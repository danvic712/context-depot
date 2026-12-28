using ContextDepot.Domain.Telemetry;

namespace ContextDepot.Application.ActivityRecords.Contracts;

/// <summary>Persists validated activity telemetry and its derived statistics.</summary>
public interface IActivityRecordRepository
{
    /// <summary>Stores a span once and updates the affected daily aggregates; returns true for a new commit.</summary>
    Task<bool> WriteAsync(OtlpSpan span, CancellationToken cancellationToken);

    /// <summary>Stores the local capture association without modifying the exportable span.</summary>
    Task<bool> WriteCaptureAsync(OtlpSpan span, Guid keyId, AgentSessions.Dtos.SessionCaptureReceipt receipt, CancellationToken cancellationToken);

    /// <summary>Atomically replaces a UTC day's aggregates from its existing events.</summary>
    Task RebuildDayAsync(DateOnly utcDay, CancellationToken cancellationToken);
}
