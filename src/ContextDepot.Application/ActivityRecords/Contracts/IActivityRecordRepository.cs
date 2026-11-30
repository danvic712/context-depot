using ContextDepot.Application.ActivityRecords.Dtos;

namespace ContextDepot.Application.ActivityRecords.Contracts;

/// <summary>Persists validated activity facts and their derived statistics.</summary>
public interface IActivityRecordRepository
{
    /// <summary>Stores a call's facts once and updates the affected UTC day aggregates in the same transaction.</summary>
    Task WriteAsync(ActivityCall call, IReadOnlyList<ActivityDelivery> deliveries, CancellationToken cancellationToken);

    /// <summary>Atomically replaces a UTC day's aggregates from its existing delivery facts.</summary>
    Task RebuildDayAsync(DateOnly utcDay, CancellationToken cancellationToken);
}
