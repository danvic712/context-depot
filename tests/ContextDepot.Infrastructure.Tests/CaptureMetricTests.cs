using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.AgentSessions.Enums;
using ContextDepot.Application.Telemetry.Dtos;
using ContextDepot.Domain.Contexts;
using ContextDepot.Domain.Contexts.Enums;
using ContextDepot.Infrastructure.Telemetry;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ContextDepot.Infrastructure.Tests;

public sealed class CaptureMetricTests
{
    private static readonly TelemetryGeneration Enabled = new(StoredTelemetrySettings.Default with { Enabled = true },
        DateTimeOffset.UnixEpoch, 42, false, false, 0);

    [Fact]
    public void Recall_signals_overlap_without_counting_duplicate_hits_or_unlocking_writes()
    {
        var signals = new List<string>();
        var metrics = new CaptureMetricSink(TimeProvider.System, NullLogger.Instance)
            .CreateScope(Enabled, (_, stage, outcome, _) => signals.Add($"{stage}/{outcome}"));
        const string text = "ContextDepot 的界面统一使用中文。";
        const string key = "contextdepot.ui";
        var item = new ValidatedMemoryCandidate(0, "fact", key, text, [new(0, text.Length, text)]);
        static ContextItem History(string name) => new(Guid.NewGuid(), Guid.NewGuid(), ContextKind.Fact,
            name, null, "ContextDepot 的索引每天自动重建。", DateTimeOffset.UnixEpoch);
        var result = CaptureQualityPolicy.Compare(item, [History(key), History("index.a"), History("index.b")],
            true, true, false, DateTimeOffset.UnixEpoch, independentAttributes: true, metrics: metrics);
        Assert.Equal("recall_incomplete", result.Reason);
        Assert.Equal(["recall/independent", "recall/occupied", "recall/truncated"], signals);
    }

    [Fact]
    public void Allowlist_preserves_route_results_and_never_exports_arbitrary_values()
    {
        var results = new List<string>();
        var sink = new CaptureMetricSink(TimeProvider.System, NullLogger.Instance);
        var metrics = sink.CreateScope(Enabled, (_, _, outcome, _) => results.Add(outcome));
        var labels = Enum.GetNames<RouteCompletion>().Select(System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName).ToArray();
        foreach (var label in labels) metrics.Observe("routing", label);
        metrics.Observe("private", "resolved");
        metrics.Observe("routing", "private");
        sink.CreateScope(Enabled with { Settings = StoredTelemetrySettings.Default },
            (_, _, outcome, _) => results.Add(outcome)).Observe("routing", "resolved");
        Assert.Equal(labels.Append("other"), results);
    }

    [Fact]
    public void Broken_logger_cannot_propagate_a_metric_failure_to_the_worker()
    {
        var logger = new Mock<ILogger>(MockBehavior.Strict);
        var metrics = new CaptureMetricSink(TimeProvider.System, logger.Object)
            .CreateScope(Enabled, (_, _, _, _) => throw new InvalidOperationException());
        metrics.Observe("commit", "committed");
        Assert.Single(logger.Invocations);
    }

    [Fact]
    public void Recording_errors_do_not_escape_and_warnings_are_limited_across_scopes()
    {
        var clock = new Clock();
        var logger = new Mock<ILogger>();
        var sink = new CaptureMetricSink(clock, logger.Object);
        void Fail() => sink.CreateScope(Enabled, (_, _, _, _) => throw new InvalidOperationException("sensitive"))
            .Observe("routing", "resolved");
        Fail();
        Fail();
        Assert.Single(logger.Invocations);
        clock.Now = clock.Now.AddMinutes(1);
        Fail();
        Assert.Equal(2, logger.Invocations.Count);
        Assert.All(logger.Invocations, invocation =>
        {
            Assert.Equal(LogLevel.Warning, invocation.Arguments[0]);
            Assert.Null(invocation.Arguments[3]);
            Assert.DoesNotContain("sensitive", invocation.Arguments[2].ToString());
        });
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
