using ContextDepot.Domain.Telemetry;
using ContextDepot.Application.ActivityRecords.Dtos;

namespace ContextDepot.Application.ActivityRecords.Contracts;

/// <summary>Writes the facts from a call whose collection decision was made at entry.</summary>
public interface IActivityRecordWriter
{
    /// <summary>Writes a completed observation atomically; returns true only for a new commit.</summary>
    /// <remarks>The optional observer sees the canonical Span only after a new commit and must isolate its own failures.</remarks>
    Task<bool> WriteAsync(ActivityCall call, IReadOnlyList<ActivityDeliveryReference> references, DateTimeOffset servedAt,
        CancellationToken cancellationToken, Action<OtlpSpan>? onCommitted = null);
}
