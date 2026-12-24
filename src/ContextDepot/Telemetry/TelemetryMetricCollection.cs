using ContextDepot.Application.AgentSessions.Contracts;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using ContextDepot.Application.ActivityRecords;
using ContextDepot.Infrastructure.Telemetry;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;

namespace ContextDepot.Telemetry;

/// <summary>Routes already allowlisted observations into a private SDK aggregation window per global revision.</summary>
internal sealed class TelemetryMetricCollection(TelemetryRuntimeState runtime, OtlpTransport transport, TimeProvider clock,
    ILogger<TelemetryMetricCollection> logger) : BackgroundService
{
    private const string HostingMeter = "Microsoft.AspNetCore.Hosting";
    private const string RequestDuration = "http.server.request.duration";
    private const string ActivityLoss = "contextdepot.activity.lost_writes";
    private const string ActivityLatency = "contextdepot.activity.write_duration";
    private const string TelemetryMeter = "ContextDepot.Telemetry";
    private const string DroppedMetric = "contextdepot.telemetry.dropped";
    private const string Attempts = "contextdepot.capture.attempts";
    private const string Duration = "contextdepot.capture.duration";

    private readonly CaptureMetricSink capture = new(clock, logger);

    /// <summary>Fence each request or worker scope against exporter configuration changes.</summary>
    internal ICaptureMetrics CaptureScope() => capture.CreateScope(runtime.Capture(), RecordCapture);

    private void RecordCapture(long epoch, string stage, string outcome, long started) =>
        Record(epoch, window =>
        {
            TagList tags = new() { { "stage", stage }, { "outcome", outcome } };
            window.AttemptsCount.Add(1, tags);
            if (started != 0) window.Elapsed.Record(Stopwatch.GetElapsedTime(started).TotalSeconds, tags);
        });

    private Window? current;
    private Window? collecting;
    private long? failedEpoch;

    public void RecordRequest(long epoch, double seconds, AspNetCoreTelemetry.ServerOperation operation)
    {
        TagList tags = default;
        if (operation.Route is { } route) tags.Add("http.route", route);
        if (operation.StatusCode is >= 100 and <= 599) tags.Add("http.response.status_code", operation.StatusCode);
        Record(epoch, window => window.HttpDuration.Record(seconds, tags));
    }

    public void RecordActivityWrite(long epoch, double milliseconds, bool lost) => Record(epoch, window =>
    {
        if (lost) window.LostWrites.Add(1);
        window.WriteDuration.Record(milliseconds);
    });

    public void RecordDrop(ExportFence fence, string reason, int count = 1) => Record(fence.Epoch, window =>
        window.Dropped.Add(count, new KeyValuePair<string, object?>("signal", fence.Metrics ? "metrics" : "traces"), new("reason", reason)), fence);

    public void ReportExporterInitializationFailure(string signal) => logger.LogWarning(
        "Could not initialize the OpenTelemetry {Signal} exporter; local operation is unaffected", signal);

    private void Record(long epoch, Action<Window> add, ExportFence? fence = null)
    {
        Window? obsolete = null;
        try
        {
            runtime.WithCurrent(value =>
            {
                if (!value.SendsMetrics || value.Epoch != epoch || (fence is { } expected && !expected.Matches(value)) ||
                    failedEpoch == epoch || !transport.CanCreateExporter) return false;
                if (current?.Epoch != epoch)
                {
                    obsolete = Replace(null);
                    try { current = new Window(epoch, transport); }
                    catch (Exception)
                    {
                        failedEpoch = epoch;
                        ReportExporterInitializationFailure("metrics");
                        return false;
                    }
                }
                add(current);
                return true;
            });
        }
        finally { obsolete?.Dispose(); }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10), clock);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                Window? obsolete = null;
                var window = runtime.WithCurrent(value =>
                {
                    if (current?.Epoch != value.Epoch || !value.SendsMetrics) obsolete = Replace(null);
                    return collecting = current;
                });
                obsolete?.Dispose();
                if (window is null) continue;
                var fence = new ExportFence(window.Epoch, Metrics: true);
                try
                {
                    if (!transport.Export(fence, () => window.Reader.Collect(20000), stoppingToken))
                        RecordDrop(fence, "send_failed");
                }
                finally
                {
                    var retired = runtime.WithCurrent(_ =>
                    {
                        collecting = null;
                        return current == window ? null : window;
                    });
                    retired?.Dispose();
                }
            }
        }
        finally { runtime.WithCurrent(_ => Replace(null))?.Dispose(); }
    }

    // Under publication lock. The collector retains disposal ownership of a window it is using.
    private Window? Replace(Window? replacement)
    {
        var previous = current;
        current = replacement;
        return previous == collecting ? null : previous;
    }

    private sealed class Window : IDisposable
    {
        private readonly Meter http;
        private readonly Meter activity;
        private readonly Meter diagnostics;
        private readonly MeterProvider provider;

        public Window(long epoch, OtlpTransport transport)
        {
            Epoch = epoch;
            var scope = new object();
            Reader = new BaseExportingMetricReader(new OtlpMetricExporter(transport.Options(metrics: true)))
                { TemporalityPreference = MetricReaderTemporalityPreference.Delta };
            provider = Sdk.CreateMeterProviderBuilder().SetResourceBuilder(TelemetryRegistration.MetricResource())
                .AddMeter(HostingMeter, ActivityTelemetry.ScopeName, TelemetryMeter)
                .AddView(instrument => ReferenceEquals(instrument.Meter.Scope, scope) ? View(instrument) : MetricStreamConfiguration.Drop)
                .SetExemplarFilter(ExemplarFilterType.AlwaysOff).AddReader(Reader).Build();
            http = new Meter(new MeterOptions(HostingMeter) { Scope = scope });
            activity = new Meter(new MeterOptions(ActivityTelemetry.ScopeName) { Scope = scope });
            diagnostics = new Meter(new MeterOptions(TelemetryMeter) { Scope = scope });
            HttpDuration = http.CreateHistogram<double>(RequestDuration, "s");
            WriteDuration = activity.CreateHistogram<double>(ActivityLatency, "ms");
            LostWrites = activity.CreateCounter<long>(ActivityLoss);
            AttemptsCount = diagnostics.CreateCounter<long>(Attempts);
            Elapsed = diagnostics.CreateHistogram<double>(Duration, "s");
            Dropped = diagnostics.CreateCounter<long>(DroppedMetric);
        }

        public long Epoch { get; }
        public BaseExportingMetricReader Reader { get; }
        public Histogram<double> HttpDuration { get; }
        public Histogram<double> WriteDuration { get; }
        public Counter<long> LostWrites { get; }
        public Counter<long> AttemptsCount { get; }
        public Histogram<double> Elapsed { get; }
        public Counter<long> Dropped { get; }

        private static MetricStreamConfiguration View(Instrument instrument) => (instrument.Meter.Name, instrument.Name) switch
        {
            (HostingMeter, RequestDuration) => new ExplicitBucketHistogramConfiguration
            {
                CardinalityLimit = 256,
                TagKeys = ["http.route", "http.response.status_code"],
                Boundaries = [0.005, 0.01, 0.025, 0.05, 0.075, 0.1, 0.25, 0.5, 0.75, 1, 2.5, 5, 7.5, 10]
            },
            (ActivityTelemetry.ScopeName, ActivityLatency) => new ExplicitBucketHistogramConfiguration
            {
                TagKeys = [], Boundaries = [1, 5, 10, 25, 50, 100, 250, 500, 1000, 2000]
            },
            (ActivityTelemetry.ScopeName, ActivityLoss) => new MetricStreamConfiguration { TagKeys = [] },
            (TelemetryMeter, Attempts or Duration) => new MetricStreamConfiguration
                { CardinalityLimit = 128, TagKeys = ["stage", "outcome"] },
            (TelemetryMeter, DroppedMetric) => new MetricStreamConfiguration { CardinalityLimit = 64, TagKeys = ["signal", "reason"] },
            _ => MetricStreamConfiguration.Drop
        };

        public void Dispose()
        {
            http.Dispose(); activity.Dispose(); diagnostics.Dispose();
            provider.Dispose();
        }
    }
}
