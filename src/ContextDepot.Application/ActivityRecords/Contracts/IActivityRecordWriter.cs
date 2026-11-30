using ContextDepot.Application.ActivityRecords.Dtos;

namespace ContextDepot.Application.ActivityRecords.Contracts;

/// <summary>Writes the facts from a call whose collection decision was made at entry.</summary>
public interface IActivityRecordWriter
{
    /// <summary>Writes a completed observation atomically, using the caller's independent audit deadline.</summary>
    Task WriteAsync(ActivityCall call, IReadOnlyList<ActivityDelivery> deliveries, CancellationToken cancellationToken);
}
