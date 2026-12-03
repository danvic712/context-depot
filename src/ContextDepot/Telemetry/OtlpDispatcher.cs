using System.Diagnostics;
using ContextDepot.Domain.Telemetry;
using ContextDepot.Infrastructure.Telemetry;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Trace;

namespace ContextDepot.Telemetry;

internal sealed class OtlpDispatcher : BackgroundService
{
    private const int TraceCapacity = 512;
    private const int MaxBatchSpans = 64;
    private readonly TelemetryRuntimeState runtime;
    private readonly OtlpTransport transport;
    private readonly TelemetryMetricCollection metrics;
    private readonly TimeProvider clock;
    // Queue membership is serialized by the runtime publication lock.
    private Queue<Pending> queue = new();
    private bool accepting = true;

    public OtlpDispatcher(TelemetryRuntimeState runtime, OtlpTransport transport, TelemetryMetricCollection metrics, TimeProvider clock)
    {
        this.runtime = runtime;
        this.transport = transport;
        this.metrics = metrics;
        this.clock = clock;
        runtime.Changed += ClearObsolete;
    }

    public void RecordProduct(Activity activity, OtlpSpan span, TelemetryGeneration entered)
    {
        var fence = new ExportFence(entered.Epoch, DisclosureEpoch: entered.DisclosureEpoch);
        if (!transport.CanCreateExporter || !fence.Matches(runtime.Capture())) return;
        try
        {
            OtlpProjection.ProductSpan(activity, span, entered.IncludeKnowledgeDetails);
            Enqueue(new Pending(fence, activity));
        }
        catch (Exception)
        {
            metrics.RecordDrop(fence, "projection");
        }
    }

    public void RecordServerSpan(Activity activity, long epoch) => Enqueue(new Pending(new ExportFence(epoch), activity));

    public void RecordServerProjectionFailure(long epoch) => metrics.RecordDrop(new ExportFence(epoch), "projection");

    private void Enqueue(Pending item)
    {
        var full = runtime.WithCurrent(current =>
        {
            if (!accepting || !item.Fence.Matches(current)) return false;
            if (queue.Count == TraceCapacity) return true;
            queue.Enqueue(item);
            return false;
        });
        if (full) metrics.RecordDrop(item.Fence, "queue_full");
    }

    private void ClearObsolete(TelemetryGeneration next) => queue = new(queue.Where(item => item.Fence.Matches(next)));

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!transport.CanCreateExporter)
        {
            StopAccepting();
            transport.ReportUnsupportedSettings();
            return;
        }

        OtlpTraceExporter exporter;
        TracerProvider provider;
        try
        {
            exporter = new OtlpTraceExporter(transport.Options(metrics: false));
            // Attach resource metadata, but subscribe to no source. Only the fenced dispatcher exports.
            provider = Sdk.CreateTracerProviderBuilder().SetResourceBuilder(TelemetryRegistration.ServiceResource())
                .AddProcessor(new SimpleActivityExportProcessor(exporter)).Build();
        }
        catch (Exception)
        {
            // A malformed process-global SDK option must not take down the Host or the local writer.
            StopAccepting();
            metrics.ReportExporterInitializationFailure("traces");
            return;
        }
        using var traceProvider = provider;
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(200), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            while (!stoppingToken.IsCancellationRequested && runtime.WithCurrent(_ => TakeBatch()) is { } batch)
            {
                // ASP.NET owns its Activity. Recheck at dispatch after the hosting callbacks have run.
                var safe = batch.Spans.Where(activity => batch.Fence.DisclosureEpoch.HasValue || AspNetCoreTelemetry.PrepareForExport(activity)).ToArray();
                if (safe.Length != batch.Spans.Count) metrics.RecordDrop(batch.Fence, "projection", batch.Spans.Count - safe.Length);
                if (safe.Length == 0) continue;
                var sent = transport.Export(batch.Fence, () =>
                {
                    using var exportBatch = new Batch<Activity>(safe, safe.Length);
                    return exporter.Export(exportBatch) == ExportResult.Success;
                }, stoppingToken);
                if (!sent) metrics.RecordDrop(batch.Fence, "send_failed", safe.Length);
            }
        }
    }

    private void StopAccepting() => runtime.WithCurrent(_ =>
    {
        accepting = false;
        queue.Clear();
        return true;
    });

    private Batch? TakeBatch()
    {
        if (!queue.TryDequeue(out var first)) return null;
        var spans = new List<Activity> { first.Span };
        while (spans.Count < MaxBatchSpans && queue.TryPeek(out var next) && first.Fence == next.Fence)
            spans.Add(queue.Dequeue().Span);
        return new Batch(first.Fence, spans);
    }

    public override void Dispose()
    {
        runtime.Changed -= ClearObsolete;
        base.Dispose();
    }

    private sealed record Pending(ExportFence Fence, Activity Span);
    private sealed record Batch(ExportFence Fence, List<Activity> Spans);
}
