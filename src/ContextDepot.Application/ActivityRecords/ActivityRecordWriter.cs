using ContextDepot.Application.AgentContext;
using ContextDepot.Domain.ActivityRecords;
using ContextDepot.Application.ActivityRecords.Contracts;
using ContextDepot.Application.ActivityRecords.Dtos;

namespace ContextDepot.Application.ActivityRecords;

/// <summary>Validates the activity write boundary and coalesces knowledge in one tool response.</summary>
public sealed class ActivityRecordWriter(IActivityRecordRepository repository) : IActivityRecordWriter
{
    /// <inheritdoc />
    public Task WriteAsync(ActivityCall call, IReadOnlyList<ActivityDelivery> deliveries, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Enum.IsDefined(call.Outcome) || call.DurationMs < 0 ||
            string.IsNullOrWhiteSpace(call.ToolName) ||
            (call.ErrorCategory is { } error && (call.Outcome != ActivityOutcome.Failed || !Enum.IsDefined(error))))
        {
            throw new ArgumentException(paramName: nameof(call), message: null);
        }

        // The entry snapshot, not the current setting, decides whether an in-flight call is written.
        return repository.WriteAsync(call with { StartedAt = call.StartedAt.ToUniversalTime() },
            NormalizeDeliveries(call, deliveries), cancellationToken);
    }

    private static ActivityDelivery[] NormalizeDeliveries(ActivityCall call, IReadOnlyList<ActivityDelivery> deliveries)
    {
        if (deliveries.Count != 0 && (call.Outcome != ActivityOutcome.Succeeded || !AgentToolNames.DeliversKnowledge(call.ToolName)))
        {
            throw new ArgumentException(paramName: nameof(deliveries), message: null);
        }

        var distinct = new Dictionary<(Guid, Guid?, Guid?), ActivityDelivery>();
        foreach (var delivery in deliveries)
        {
            var isContext = delivery.ContextItemId.HasValue;
            if (delivery.CallId != call.Id || isContext == delivery.DocumentId.HasValue ||
                !Enum.IsDefined(delivery.Presentation) || delivery.Presentation.IsDocument() == isContext)
            {
                throw new ArgumentException(paramName: nameof(deliveries), message: null);
            }

            var versions = isContext ? [] : delivery.VersionBuckets.Select(NormalizeVersion).Distinct().ToArray();
            if (!isContext && versions.Length == 0)
            {
                versions = [ActivityCodes.UnknownVersion];
            }

            var key = (delivery.WorkspaceId, delivery.ContextItemId, delivery.DocumentId);
            if (distinct.TryGetValue(key, out var existing))
            {
                distinct[key] = existing with { VersionBuckets = existing.VersionBuckets.Union(versions).ToArray() };
            }
            else
            {
                distinct.Add(key, delivery with { ServedAt = delivery.ServedAt.ToUniversalTime(), VersionBuckets = versions });
            }
        }

        return [.. distinct.Values];
    }

    private static string NormalizeVersion(string? version) =>
        version is not null && ActivityCodes.IsVersionHash(version) ? version.ToLowerInvariant() : ActivityCodes.UnknownVersion;
}
