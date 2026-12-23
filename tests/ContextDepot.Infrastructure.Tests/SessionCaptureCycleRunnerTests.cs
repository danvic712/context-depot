using Moq;
using ContextDepot.Application.Contexts.Contracts;
using ContextDepot.Domain.Contexts;
using ContextDepot.Domain.Contexts.Enums;
using ContextDepot.Infrastructure.Jobs;
using ContextDepot.Infrastructure.Repositories;
using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.AgentSessions.Contracts;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.AgentSessions.Enums;
using ContextDepot.Domain.AgentSessions;
using ContextDepot.Application.Shared.Safety;
using ContextDepot.Infrastructure.AgentSessions;
using ContextDepot.Infrastructure.Access;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ContextDepot.Infrastructure.Tests;

public sealed class SessionCaptureCycleRunnerTests(Xunit.Abstractions.ITestOutputHelper output)
{
    [Theory]
    [InlineData("skipped", "skipped_unauthorized", false, RouteCompletion.Unauthorized)]
    [InlineData("skipped", "skipped_expired", false, RouteCompletion.Expired)]
    [InlineData("pending", null, true, RouteCompletion.Paused)]
    [InlineData("failed", "retry_exhausted", false, RouteCompletion.RetryExhausted)]
    [InlineData("resolved", null, false, RouteCompletion.Resolved)]
    public void Final_route_state_overrides_a_proposed_resolution(string state, string? code, bool paused, RouteCompletion expected)
    {
        var route = new SessionCaptureTurnRoute { State = state, ResultCode = code };
        Assert.Equal(expected, SessionCaptureInboxRepository.CommittedOutcome(route, paused, deferred: false));
    }

    [Theory]
    [InlineData(true, false, "Retry")]
    [InlineData(true, true, "Failed")]
    [InlineData(false, false, "Failed")]
    public async Task Processing_metrics_follow_the_queue_after_a_provider_error(bool transient, bool exhausted, string expected)
    {
        var options = new MutableMonitor { CurrentValue = new() { Enabled = true } };
        var queue = new Queue
        {
            Turn = Turn("fixture"), OnFinish = () => options.CurrentValue = new() { Enabled = false },
            Exhausted = exhausted
        };
        var metrics = new Mock<ICaptureMetrics>();
        var extraction = new Mock<IMemoryExtractionService>();
        extraction.Setup(x => x.ExtractAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(transient ? new OperationCanceledException() : new InvalidOperationException());
        using var provider = Provider(queue, new EmptyInbox(), () => new MemoryCaptureProcessor(new Authorized(),
            extraction.Object, Mock.Of<IContextAppService>(), new HighConfidenceSecretDetector(), new SwitchGuardedPlans(options),
            new GrantedBudget(), Mock.Of<ICaptureBatch>()), metrics.Object);
        await Runner(provider, options).RunAsync(default);
        Assert.Contains(transient ? "finish::Retry" : "finish:extraction_failed:Failed", queue.Calls);
        metrics.Verify(x => x.Observe("processing", expected, It.IsAny<long>()), Times.Once);
        metrics.VerifyNoOtherCalls();
    }

    [Fact]
    public void A_stale_worker_cannot_claim_completion_by_its_successor()
    {
        var now = DateTimeOffset.UnixEpoch;
        var first = Turn("fixture");
        var second = first with { LeaseToken = Guid.NewGuid() };
        var messages = new[] { first.UserEventId, first.AssistantEventId }.Select(id => new SessionCaptureEvent
        {
            Id = id, AccessKeyId = first.AccessKeyId, WorkspaceId = first.WorkspaceId, CreatedAt = now,
            LeaseToken = second.LeaseToken, LeaseUntil = now.AddMinutes(1), Status = "processing"
        }).ToArray();
        Assert.False(SessionCaptureRepository.OwnsLease(first, messages, now, 24));
        Assert.True(SessionCaptureRepository.OwnsLease(second, messages, now, 24));
        foreach (var message in messages)
            SessionCapturePolicy.Complete(message, "saved", SessionCaptureDisposition.Completed, 0, now);
        Assert.False(SessionCaptureRepository.OwnsLease(first, messages, now, 24));
    }

    [Fact]
    public async Task A_committed_batch_reports_once_without_finalizing_the_same_lease_again()
    {
        var options = new MutableMonitor { CurrentValue = new() { Enabled = true } };
        var turns = new Queue<CapturedTurn>();
        turns.Enqueue(Turn("fixture") with { Plan = new(ValidatedExtractionPlan.CurrentVersion, []) });
        var queue = new Queue { Next = () => turns.TryDequeue(out var turn) ? turn : null };
        var metrics = new Mock<ICaptureMetrics>();
        var batch = new Mock<ICaptureBatch>();
        batch.Setup(x => x.ExecuteAsync(It.IsAny<CapturedTurn>(), It.IsAny<IReadOnlyDictionary<int, PreparedCaptureContext>>(),
            It.IsAny<CancellationToken>())).ReturnsAsync(new CaptureProcessingResult(SessionCaptureDisposition.Completed,
                "skipped_no_new_memory") { Committed = true });
        using var provider = Provider(queue, new EmptyInbox(), () => new MemoryCaptureProcessor(new Authorized(),
            Mock.Of<IMemoryExtractionService>(), Mock.Of<IContextAppService>(), new HighConfidenceSecretDetector(),
            new SwitchGuardedPlans(options), new GrantedBudget(), batch.Object), metrics.Object);
        await Runner(provider, options).RunAsync(default);
        Assert.DoesNotContain(queue.Calls, call => call.StartsWith("finish:"));
        metrics.Verify(x => x.Observe("processing", "Completed", It.IsAny<long>()), Times.Once);
        metrics.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Live_switch_keeps_cleanup_running_but_only_claims_when_enabled()
    {
        var options = new MutableMonitor(); var queue = new Queue(); var inbox = new EmptyInbox();
        using var provider = Provider(queue, inbox);
        var runner = Runner(provider, options);
        await runner.RunAsync(default);
        Assert.Equal(["cleanup"], queue.Calls);
        options.CurrentValue = new() { Enabled = true };
        await runner.RunAsync(default);
        Assert.Equal(["cleanup", "cleanup", "claim"], queue.Calls);
        options.CurrentValue = new() { Enabled = false };
        await runner.RunAsync(default);
        Assert.Equal(["cleanup", "cleanup", "claim", "cleanup"], queue.Calls);
        options.CurrentValue = new() { Enabled = true };
        await runner.RunAsync(default);
        Assert.Equal(["cleanup", "cleanup", "claim", "cleanup", "cleanup", "claim"], queue.Calls);
        Assert.Equal(4, inbox.Cleanups);
    }

    [Fact]
    public async Task Disabling_after_claim_allows_claimed_work_to_finish_without_authorization()
    {
        var options = new MutableMonitor { CurrentValue = new() { Enabled = true } };
        var turn = Turn("user");
        var queue = new Queue { Turn = turn, OnClaim = () => options.CurrentValue = new() { Enabled = false } };
        using var provider = Provider(queue, new EmptyInbox(), () => UnauthorizedProcessor());
        await Runner(provider, options).RunAsync(default);
        Assert.False(options.CurrentValue.Enabled);
        Assert.Equal(["cleanup", "claim", "finish:skipped_unauthorized:Completed"], queue.Calls);
    }

    [Fact]
    public async Task Disabling_before_plan_commit_rejects_inflight_model_result()
    {
        const string quote = "项目的持久化数据保存在 PostgreSQL 数据库中。";
        var options = new MutableMonitor { CurrentValue = new() { Enabled = true } };
        var queue = new Queue { Turn = Turn(quote) };
        var extraction = new DelayedExtraction(); var plans = new SwitchGuardedPlans(options);
        using var provider = Provider(queue, new EmptyInbox(), () => new MemoryCaptureProcessor(new Authorized(), extraction,
            Mock.Of<IContextAppService>(), new HighConfidenceSecretDetector(), plans, new GrantedBudget(), Mock.Of<ICaptureBatch>()));
        var runner = Runner(provider, options);
        var running = runner.RunAsync(default);
        await extraction.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        options.CurrentValue = new() { Enabled = false };
        extraction.Result.SetResult([new MemoryCandidate("fact", "project.database", quote, quote, 0.95m)]);
        await running.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, plans.StoreAttempts);
        Assert.Equal(["cleanup", "claim", "finish::Failed"], queue.Calls);
        await runner.RunAsync(default);
        Assert.Equal("cleanup", queue.Calls[^1]);
    }

    [Fact]
    public async Task Wakeup_skips_cleanup_and_bounds_backlog()
    {
        var options = new MutableMonitor { CurrentValue = new() { Enabled = true } };
        var queue = new Queue { Turn = Turn("example") };
        using var provider = Provider(queue, new EmptyInbox(), () => UnauthorizedProcessor());
        await Runner(provider, options).WakeAsync(default);
        Assert.DoesNotContain("cleanup", queue.Calls);
        Assert.Equal(8, queue.Calls.Count(x => x == "claim"));
        Assert.Equal(8, queue.Calls.Count(x => x == "finish:skipped_unauthorized:Completed"));
    }

    [Fact]
    public async Task Pending_signals_coalesce_into_one_batch()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finishes = 0;
        var queue = new Queue
        {
            Turn = Turn("example"),
            OnFinish = () => { if (++finishes == 8) done.TrySetResult(); }
        };
        using var provider = Provider(queue, new EmptyInbox(), () =>
            UnauthorizedProcessor());
        var runner = Runner(provider, new MutableMonitor { CurrentValue = new() { Enabled = true } });
        using var wakeup = new CaptureWakeup(runner, NullLogger<CaptureWakeup>.Instance);
        for (var i = 0; i < 100; i++) wakeup.Signal();
        await wakeup.StartAsync(default);
        try { await done.Task.WaitAsync(TimeSpan.FromSeconds(5)); }
        finally { await wakeup.StopAsync(default); }
        Assert.Equal(8, finishes);
        Assert.Equal(8, queue.Calls.Count(x => x == "finish:skipped_unauthorized:Completed"));
    }

    [Fact]
    public async Task Extraction_backlog_still_checks_routing_between_claims_and_across_batches()
    {
        var order = new List<string>();
        var queue = new Queue { Turn = Turn("example"), OnClaim = () => order.Add("extract") };
        var inbox = new EmptyInbox { OnScan = () => order.Add("route") };
        using var provider = Provider(queue, inbox, () =>
            UnauthorizedProcessor());
        var runner = Runner(provider, new MutableMonitor { CurrentValue = new() { Enabled = true } });
        await runner.WakeAsync(default);
        await runner.RunAsync(default);
        Assert.Equal(16, queue.Calls.Count(x => x == "finish:skipped_unauthorized:Completed"));
        Assert.Equal(Enumerable.Range(0, 31).Select(i => i % 2 == 0 ? "extract" : "route"), order);
    }

    private static MemoryCaptureProcessor UnauthorizedProcessor() => new(new NoAccess(),
        Mock.Of<IMemoryExtractionService>(), Mock.Of<IContextAppService>(), new HighConfidenceSecretDetector(),
        Mock.Of<ISessionCapturePlanRepository>(), new GrantedBudget(), Mock.Of<ICaptureBatch>());

    private sealed class Replay
    {
        public Guid? BlockedKey { get; set; }
        public int Reservations { get; private set; }
        public int Extractions { get; private set; }
        public int Verifications { get; private set; }
        public List<Guid> Commits { get; } = [];

        public MemoryCaptureProcessor Processor()
        {
            var budget = new Mock<ISessionCaptureCallBudget>();
            budget.Setup(x => x.TryReserveAsync(It.IsAny<CaptureWorkLease>(), It.IsAny<ProviderCallKind>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((CaptureWorkLease lease, ProviderCallKind _, CancellationToken _) =>
                {
                    Reservations++;
                    return lease.KeyId == BlockedKey ? new BudgetReservation("wait", DateTimeOffset.UnixEpoch.AddHours(1))
                        : new BudgetReservation("granted");
                });
            var extractor = new Mock<IMemoryExtractionService>();
            extractor.Setup(x => x.ExtractAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string user, string _, CancellationToken _) =>
                {
                    Extractions++;
                    return (IReadOnlyList<MemoryCandidate>)[new("fact", "project.database", user, user)];
                });
            var plans = new Mock<ISessionCapturePlanRepository>();
            plans.Setup(x => x.StorePlanAsync(It.IsAny<CapturedTurn>(), It.IsAny<ValidatedExtractionPlan>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new LeaseCommitResult("committed"));
            var contexts = new Mock<IContextAppService>();
            contexts.Setup(x => x.PrepareCaptureContext(It.IsAny<CapturedTurn>(), It.IsAny<ValidatedMemoryCandidate>(), "project"))
                .Returns((CapturedTurn turn, ValidatedMemoryCandidate candidate, string _) =>
                    new PreparedCaptureContext(new ContextItem(Guid.NewGuid(), turn.WorkspaceId, ContextKind.Fact,
                        candidate.Key, null, candidate.Summary, DateTimeOffset.UnixEpoch)));
            var batch = new Mock<ICaptureBatch>();
            batch.Setup(x => x.ExecuteAsync(It.IsAny<CapturedTurn>(), It.IsAny<IReadOnlyDictionary<int, PreparedCaptureContext>>(),
                It.IsAny<CancellationToken>())).Returns((CapturedTurn turn,
                    IReadOnlyDictionary<int, PreparedCaptureContext> items, CancellationToken ct) =>
                    ExecuteAsync(turn, items, budget.Object, ct));
            return new(new Authorized(), extractor.Object, contexts.Object, new HighConfidenceSecretDetector(),
                plans.Object, budget.Object, batch.Object);
        }

        private Task<CaptureProcessingResult> ExecuteAsync(CapturedTurn turn,
            IReadOnlyDictionary<int, PreparedCaptureContext> items, ISessionCaptureCallBudget budget, CancellationToken ct)
        {
            var verdicts = new Dictionary<int, string>();
            return CaptureTurnWorkflow.RunAsync(turn, items, verdicts, false, false,
                (item, _) => Task.FromResult(CaptureQualityPolicy.Compare(item, [], false, false, true, DateTimeOffset.UnixEpoch)),
                async pending =>
                {
                    var reservation = await budget.TryReserveAsync(new CaptureWorkLease(turn.AccessKeyId, "extraction",
                        turn.UserEventId, turn.LeaseToken!.Value), ProviderCallKind.VerificationChat, ct);
                    if (reservation.Status != "granted") return reservation;
                    Verifications++;
                    foreach (var item in pending) verdicts[item.Index] = "supported";
                    return null;
                },
                decisions =>
                {
                    Assert.Equal("created", Assert.Single(decisions).Outcome);
                    Commits.Add(turn.UserEventId);
                    return Task.FromResult(new CaptureProcessingResult(SessionCaptureDisposition.Completed, "saved"));
                });
        }
    }

    [Fact]
    public async Task Deferred_key_does_not_block_another_key()
    {
        var a = Turn("项目的持久化数据保存在 PostgreSQL 数据库中。");
        var b = Turn(a.UserContent);
        var replay = new Replay { BlockedKey = a.AccessKeyId };
        var turns = new Queue<CapturedTurn>([a, b]);
        var now = DateTimeOffset.UnixEpoch;
        var deferred = new List<(CapturedTurn Turn, DateTimeOffset Due)>();
        var queue = new Queue
        {
            Next = () =>
            {
                var index = deferred.FindIndex(x => x.Due <= now);
                if (index < 0) return turns.TryDequeue(out var t) ? t : null;
                var pending = deferred[index].Turn;
                deferred.RemoveAt(index);
                return pending;
            },
            OnResult = (turn, result) =>
            {
                if (result.Disposition == SessionCaptureDisposition.Retry && result.LastErrorCode == "budget_wait")
                    deferred.Add((turn, result.NotBefore!.Value));
            }
        };
        using var provider = Provider(queue, new EmptyInbox(), replay.Processor);
        var runner = Runner(provider, new MutableMonitor { CurrentValue = new() { Enabled = true } });
        await runner.WakeAsync(default);
        Assert.Equal(now.AddHours(1), Assert.Single(deferred).Due);
        now = now.AddMinutes(59);
        await runner.WakeAsync(default);
        await runner.RunAsync(default);
        Assert.Equal(3, replay.Reservations);
        Assert.Equal(1, replay.Extractions);
        Assert.Equal([b.UserEventId], replay.Commits);
        now = now.AddMinutes(1);
        replay.BlockedKey = null;
        await runner.RunAsync(default);
        Assert.Empty(deferred);
        Assert.Equal(5, replay.Reservations);
        Assert.Equal(2, replay.Verifications);
        Assert.Equal([b.UserEventId, a.UserEventId], replay.Commits);
    }

    private sealed class ReplayClock : TimeProvider
    {
        public long Seconds { get; set; }
        public override long TimestampFrequency => 1;
        public override long GetTimestamp() => Seconds;
    }

    [Theory]
    [InlineData(1, 2, 62, 2)]
    [InlineData(12, 2, 128, 68)]
    [InlineData(2, 21, 141, 81)]
    public async Task Replay_extraction_queue_with_fixed_service_time(int count, int seconds, int batchLast, int wakeLast)
    {
        // An isolated extraction lane took one claim per minute before batching.
        var baseline = Enumerable.Range(1, count).Select(i => 60L * i + seconds).ToArray();
        Report("scheduled-single", baseline);
        foreach (var wake in new[] { false, true })
        {
            var clock = new ReplayClock();
            var turns = new Queue<CapturedTurn>(Enumerable.Range(0, count).Select(i => Turn($"项目第 {i} 个服务使用 PostgreSQL 数据库。")));
            var completed = new List<long>();
            var queue = new Queue
            {
                Next = () => turns.TryDequeue(out var turn) ? turn : null,
                OnFinish = () => { clock.Seconds += seconds; completed.Add(clock.Seconds); }
            };
            var replay = new Replay();
            using var provider = Provider(queue, new EmptyInbox(), replay.Processor);
            var runner = new SessionCaptureCycleRunner(provider.GetRequiredService<IServiceScopeFactory>(),
                new MutableMonitor { CurrentValue = new() { Enabled = true } },
                NullLogger<SessionCaptureCycleRunner>.Instance, clock);
            if (wake) await runner.WakeAsync(default);
            for (int minute = 1; turns.Count > 0 && minute <= count; minute++)
            {
                clock.Seconds = minute * 60;
                await runner.RunAsync(default);
            }
            Report(wake ? "wake" : "scheduled-batch", completed);
            Assert.Equal(count * 2, replay.Reservations);
            Assert.Equal(count, replay.Extractions);
            Assert.Equal(count, replay.Verifications);
            Assert.Equal(count, replay.Commits.Distinct().Count());
            Assert.Equal(count, queue.Calls.Count(x => x == "finish:saved:Completed"));
            Assert.Equal(count, completed.Count);
            Assert.Equal(wake ? wakeLast : batchLast, completed[^1]);
            Assert.Equal(count, completed.Distinct().Count());
        }

        void Report(string mode, IReadOnlyList<long> times)
        {
            long P(double p) => times[(int)Math.Ceiling(times.Count * p) - 1];
            output.WriteLine($"{mode} n={count} service={seconds}s finish=[{string.Join(",", times)}] p50={P(.5)} p95={P(.95)} perMinute={count * 60d / times[^1]:F2}");
        }
    }

    private static CapturedTurn Turn(string quote) => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
        DateTimeOffset.UtcNow.AddMinutes(1), quote, "好的。", LeaseToken: Guid.NewGuid());
    private static ServiceProvider Provider(Queue queue, EmptyInbox inbox, Func<MemoryCaptureProcessor>? processor = null,
        ICaptureMetrics? metrics = null)
    {
        var services = new ServiceCollection();
        services.AddScoped<WorkspaceAccessContext>();
        services.AddSingleton<ISessionCaptureRepository>(queue);
        services.AddSingleton<ISessionCaptureInboxRepository>(inbox);
        if (metrics is not null) services.AddSingleton(metrics);
        if (processor is not null) services.AddScoped(_ => processor());
        return services.BuildServiceProvider();
    }
    private static SessionCaptureCycleRunner Runner(ServiceProvider provider, MutableMonitor options) =>
        new(provider.GetRequiredService<IServiceScopeFactory>(), options, NullLogger<SessionCaptureCycleRunner>.Instance);

    private sealed class SwitchGuardedPlans(MutableMonitor options) : ISessionCapturePlanRepository
    {
        public int StoreAttempts { get; private set; }
        public Task<LeaseCommitResult> StorePlanAsync(CapturedTurn turn, ValidatedExtractionPlan plan, CancellationToken cancellationToken)
        {
            StoreAttempts++;
            Assert.False(options.CurrentValue.Enabled);
            return Task.FromResult(new LeaseCommitResult("lease_lost"));
        }
        public Task<CaptureCandidateOutcome> SaveCandidateAsync(CapturedTurn turn, int index, PreparedCaptureContext context, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<LeaseCommitResult> RejectCandidateAsync(CapturedTurn turn, int index, string reason, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
    private sealed class GrantedBudget : ISessionCaptureCallBudget
    {
        public Task<BudgetReservation> TryReserveAsync(CaptureWorkLease lease, ProviderCallKind kind, CancellationToken cancellationToken) => Task.FromResult(new BudgetReservation("granted"));
    }
    private sealed class EmptyInbox : ISessionCaptureInboxRepository
    {
        public int Cleanups { get; private set; }
        public Task<SessionCaptureReceipt> AcceptAsync(AuthorizedCaptureEnvelope envelope, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Action? OnScan { get; init; }
        public Task<IReadOnlyList<RouteLocator>> FindRoutingCandidatesAsync(int limit, CancellationToken cancellationToken)
        {
            OnScan?.Invoke();
            return Task.FromResult<IReadOnlyList<RouteLocator>>([]);
        }
        public Task<RouteLease?> TryClaimRouteAsync(RouteLocator locator, CancellationToken cancellationToken) => Task.FromResult<RouteLease?>(null);
        public Task<bool> StoreRoutingVectorAsync(RouteLease lease, string vector, string hash, string fingerprint, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<RouteCompletion> CompleteRouteAsync(RouteLease lease, RouteDecision decision, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> PromoteAsync(RouteLocator locator, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<IReadOnlyList<RouteLocator>> FindPromotableAsync(int limit, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<RouteLocator>>([]);
        public Task<int> CleanupAsync(int limit, CancellationToken cancellationToken) { Cleanups++; return Task.FromResult(0); }
    }
    private sealed class Authorized : ISessionCaptureAuthorization
    {
        public Task<string?> AuthorizeAsync(CapturedTurn turn, CancellationToken cancellationToken) => Task.FromResult<string?>("project");
    }
    private sealed class NoAccess : ISessionCaptureAuthorization
    {
        public Task<string?> AuthorizeAsync(CapturedTurn turn, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }
    private sealed class DelayedExtraction : IMemoryExtractionService
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<IReadOnlyList<MemoryCandidate>> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<IReadOnlyList<MemoryCandidate>> ExtractAsync(string user, string assistant, CancellationToken cancellationToken)
        { Started.SetResult(); return Result.Task.WaitAsync(cancellationToken); }
    }
    private sealed class MutableMonitor : IOptionsMonitor<SessionCaptureOptions>
    {
        public SessionCaptureOptions CurrentValue { get; set; } = new();
        public SessionCaptureOptions Get(string? name) => CurrentValue;
        public IDisposable? OnChange(Action<SessionCaptureOptions, string?> listener) => null;
    }
    private sealed class Queue : ISessionCaptureRepository
    {
        public List<string> Calls { get; } = [];
        public CapturedTurn? Turn { get; init; }
        public Func<CapturedTurn?>? Next { get; init; }
        public Action<CapturedTurn, CaptureProcessingResult>? OnResult { get; init; }
        public bool Exhausted { get; init; }
        public Action? OnFinish { get; init; }
        public Action? OnClaim { get; init; }
        public Task CleanupAsync(CancellationToken cancellationToken) { Calls.Add("cleanup"); return Task.CompletedTask; }
        public Task<CapturedTurn?> ClaimAsync(CancellationToken cancellationToken)
        { Calls.Add("claim"); OnClaim?.Invoke(); return Task.FromResult(Next is null ? Turn : Next()); }
        public Task<SessionCaptureReceipt> EnqueueAsync(SessionCaptureEvent message, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<SessionCaptureReceipt> EnqueueTurnAsync(SessionCaptureEvent user, SessionCaptureEvent assistant, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<SessionCaptureDisposition?> FinishAsync(CapturedTurn turn, CaptureProcessingResult result, CancellationToken cancellationToken)
        {
            if (Next is null) Assert.Same(Turn, turn);
            OnResult?.Invoke(turn, result);
            OnFinish?.Invoke();
            Calls.Add($"finish:{result.ResultCode}:{result.Disposition}");
            return Task.FromResult<SessionCaptureDisposition?>(Exhausted ? SessionCaptureDisposition.Failed : result.Disposition);
        }
    }
}
