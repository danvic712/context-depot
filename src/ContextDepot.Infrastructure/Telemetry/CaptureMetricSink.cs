using ContextDepot.Application.AgentSessions.Contracts;
using Microsoft.Extensions.Logging;

namespace ContextDepot.Infrastructure.Telemetry;

/// <summary>Bound capture labels and isolate exporter failures across all worker and request scopes.</summary>
public sealed class CaptureMetricSink(TimeProvider clock, ILogger logger)
{
    private long nextWarning;

    /// <summary>Capture the configuration generation once so a late result cannot reach a different collector.</summary>
    public ICaptureMetrics CreateScope(TelemetryGeneration snapshot, Action<long, string, string, long> record) =>
        new Observer(this, snapshot, record);

    private sealed class Observer(CaptureMetricSink owner, TelemetryGeneration snapshot,
        Action<long, string, string, long> record) : ICaptureMetrics
    {
        public void Observe(string stage, string outcome, long started = 0)
        {
            if (!snapshot.SendsMetrics) return;
            if (stage is not ("explicit" or "auto" or "pair" or "routing" or "extraction" or "validation" or
                "verification" or "recall" or "commit" or "candidate" or "processing" or "RoutingEmbedding" or
                "RoutingChat" or "ExtractionChat" or "VerificationChat" or "CandidateEmbedding")) return;
            var label = outcome switch
            {
                "accepted" or "disabled" or "skipped" or "ready" or "resolved" or "no_match" or "ambiguous" or
                "awaiting_workspace" or "paused" or "unauthorized" or "retry_exhausted" or "occupied" or "independent" or
                "prepare" or "committed" or "no_memory" or "transient_failure" or "permanent_failure" or "sensitive" or
                "empty" or "nonempty" or "valid" or "invalid_evidence" or "semantic_mismatch" or "insufficient_support" or
                "safety_rejected" or "insufficient" or "contradicted" or "supported" or "conflict" or "incomplete" or "complete" or "truncated" or "degraded" or
                "created" or "reused" or "same_turn" or "supersedes" or "refinement" or "uncertain_relation" or
                "recall_incomplete" or "granted" or "budget_deferred" or "expired" or "wait" or "lease_lost" or "exhausted" or
                "Completed" or "Failed" or "Retry" or "invalid_response" or "failed" or "returned" or "cancelled" => outcome,
                _ => "other"
            };
            try { record(snapshot.Epoch, stage, label, started); }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                owner.Warn();
            }
        }
    }

    private void Warn()
    {
        // No exception payload or request fields. Never report a lost metric through the same metric sink.
        var now = clock.GetUtcNow().Ticks;
        var next = Volatile.Read(ref nextWarning);
        if (now < next || Interlocked.CompareExchange(ref nextWarning, now + TimeSpan.TicksPerMinute, next) != next) return;
        const string warning = "Could not record capture metrics. Capture continues. Further warnings suppressed for one minute.";
        try { logger.LogWarning(warning); }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            System.Diagnostics.Trace.TraceWarning(warning);
        }
    }
}
