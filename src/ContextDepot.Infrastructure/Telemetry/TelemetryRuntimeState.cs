using ContextDepot.Application.Telemetry.Dtos;

namespace ContextDepot.Infrastructure.Telemetry;

/// <summary>Serializes publication with queue admission and the initiation of HTTP sends.</summary>
/// <param name="clock">Provides UTC start times for exporter generations.</param>
public sealed class TelemetryRuntimeState(TimeProvider clock)
{
    private readonly object gate = new();
    private TelemetryGeneration current = new(StoredTelemetrySettings.Default, clock.GetUtcNow(), 0, false, false, 0);

    private long disclosureRevision;

    /// <summary>Notifies subscribers of a new generation while holding the publication lock.</summary>
    public event Action<TelemetryGeneration>? Changed;

    /// <summary>Returns the current immutable generation for evaluating eligibility.</summary>
    public TelemetryGeneration Capture() => WithCurrent(value => value);

    /// <summary>Runs an operation under the same lock used to publish new generations.</summary>
    /// <typeparam name="T">The result of the operation.</typeparam>
    /// <param name="operation">The short synchronous operation to run with the current generation.</param>
    /// <returns>The result of the operation.</returns>
    public T WithCurrent<T>(Func<TelemetryGeneration, T> operation)
    {
        lock (gate) return operation(current);
    }

    internal void Publish(StoredTelemetrySettings? settings = null, ActivityCapturePolicy? capture = null)
    {
        lock (gate)
        {
            var next = current;
            if (settings is not null && settings != current.Settings)
                next = next with { Settings = settings, StartedAt = clock.GetUtcNow(), Epoch = current.Epoch + 1 };
            if (capture is { } policy)
            {
                next = next with { CollectionEnabled = policy.CollectionEnabled };
                if (policy.DisclosureRevision != disclosureRevision || policy.IncludeKnowledgeDetails != current.IncludeKnowledgeDetails)
                {
                    disclosureRevision = policy.DisclosureRevision;
                    next = next with { IncludeKnowledgeDetails = policy.IncludeKnowledgeDetails, DisclosureEpoch = current.DisclosureEpoch + 1 };
                }
            }
            if (next == current) return;
            current = next;
            Changed?.Invoke(next);
        }
    }
}
