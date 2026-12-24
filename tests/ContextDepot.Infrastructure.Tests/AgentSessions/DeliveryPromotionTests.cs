using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.AgentSessions.Contracts;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Domain.AgentSessions;
using ContextDepot.Infrastructure.Access;
using ContextDepot.Infrastructure.AgentSessions;
using ContextDepot.Tests.Replay;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ContextDepot.Infrastructure.Tests.AgentSessions;

/// <summary>Q11-F exercises the real wake scan against a synthetic, already resolved inbox.</summary>
public sealed class DeliveryPromotionTests
{
    [Theory]
    [InlineData("ready")]
    [InlineData("revoked")]
    [InlineData("cleaned")]
    [InlineData("expired")]
    public async Task Scan_revalidates_after_transient_failure_and_does_not_replay_previous_confirmation(string state)
    {
        var locator = new RouteLocator(Guid.NewGuid(), Guid.NewGuid());
        var route = new SessionCaptureTurnRoute
        {
            State = "resolved", CreatedAt = DateTimeOffset.UnixEpoch, ExpiresAt = DateTimeOffset.UnixEpoch.AddSeconds(10),
            ExtractionAttemptCount = 1, VerificationAttemptCount = 2, PersistenceAttemptCount = 3
        };
        var now = route.CreatedAt.AddSeconds(2);
        List<SessionCaptureEvent> events = [];
        var attempts = 0;
        var sourceCount = 2;
        var granted = true;
        var inbox = new Mock<ISessionCaptureInboxRepository>(MockBehavior.Strict);
        inbox.Setup(x => x.FindRoutingCandidatesAsync(64, It.IsAny<CancellationToken>())).ReturnsAsync(Array.Empty<RouteLocator>());
        inbox.Setup(x => x.FindPromotableAsync(16, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => route.State == "resolved" && sourceCount == 2 ? new[] { locator } : Array.Empty<RouteLocator>());
        inbox.Setup(x => x.PromoteAsync(locator, It.IsAny<CancellationToken>())).ReturnsAsync(() =>
        {
            if (++attempts == 1) return false;
            if (route.State != "resolved") return false;
            if (!granted || now >= route.ExpiresAt)
            {
                route.State = "skipped";
                return false;
            }
            var user = new SessionCaptureEvent { Phase = "user", CaptureExpiresAt = route.ExpiresAt };
            SessionCapturePolicy.TransferAttempts(route, user);
            events.Add(user);
            events.Add(new() { Phase = "assistant", CaptureExpiresAt = route.ExpiresAt });
            route.State = "promoted";
            route.PromotedAt = now;
            return true;
        });

        var queue = new Mock<ISessionCaptureRepository>(MockBehavior.Strict);
        queue.Setup(x => x.ClaimAsync(It.IsAny<CancellationToken>())).ReturnsAsync((CapturedTurn?)null);
        await using var services = new ServiceCollection().AddScoped<WorkspaceAccessContext>()
            .AddSingleton(inbox.Object).AddSingleton(queue.Object).BuildServiceProvider();
        var options = Mock.Of<IOptionsMonitor<SessionCaptureOptions>>(o => o.CurrentValue == new SessionCaptureOptions { Enabled = true });
        var runner = new SessionCaptureCycleRunner(services.GetRequiredService<IServiceScopeFactory>(), options,
            NullLogger<SessionCaptureCycleRunner>.Instance);

        // Simulate the initial promotion separately: route resolution itself requires a database snapshot.
        Assert.False(await inbox.Object.PromoteAsync(locator, default));
        Assert.Empty(events);
        var retryAt = state == "expired" ? route.ExpiresAt : now.AddSeconds(2);
        var store = new ContinuityReplay { Now = Tick(now) };
        var owner = new ContinuityReplay.Identity("auto-omitted");
        // Schedule the visibility boundary on the same clock as the wake scan.
        store.Admit(new("P", null, "ContextDepot 开发环境的后台任务，一是 Hangfire，二是 Quartz。", owner,
            "depot", PromotedAt: Tick(retryAt), Expires: Tick(route.ExpiresAt)));
        var first = new ContinuityReplay.Node("C", "P", "就按第二个定。", owner, null);
        store.Admit(first);
        Assert.Null(store.Select(first, 3));
        Assert.Equal("handoff", store.Stop);
        Assert.Equal(["P"], store.Metadata);

        now = retryAt;
        if (state == "cleaned") sourceCount = 0;
        granted = state != "revoked";
        await runner.WakeAsync(default);
        await runner.WakeAsync(default);
        inbox.Verify(x => x.FindPromotableAsync(16, It.IsAny<CancellationToken>()), Times.Exactly(2));
        Assert.Equal(state == "cleaned" ? 1 : 2, attempts);
        Assert.Equal(state == "ready" ? now : (DateTimeOffset?)null, route.PromotedAt);

        store.Now = Tick(now);
        if (sourceCount == 0) store.Events.Remove("P");
        else if (!granted) store.Events["P"] = store.Events["P"] with { Accessible = false };
        Assert.Null(store.Select(first, 3));
        Assert.Equal("handoff", store.Stop);
        Assert.Equal(["P"], store.Metadata);
        Assert.Empty(store.Reads);

        var second = first with { Id = "C2" };
        store.Admit(second);
        var decision = store.Select(second, 3);
        if (state != "ready")
        {
            Assert.Null(decision);
            Assert.Equal(state switch
            {
                "cleaned" => "missing", "revoked" => "invalid", "expired" => "expired",
                _ => throw new ArgumentOutOfRangeException(nameof(state))
            }, store.Stop);
            Assert.Empty(events);
            Assert.Empty(store.Reads);
            return;
        }
        var plan = Assert.IsType<ContinuityReplay.Plan>(decision);
        Assert.True(store.Valid(plan));
        Assert.Equal("Quartz", plan.Fact.Value);
        Assert.Equal(["P", "C2"], plan.Quotes.Select(q => q.Event));
        Assert.Equal(["P"], store.Reads);
        Assert.Equal(["user", "assistant"], events.Select(e => e.Phase));
        Assert.All(events, e => Assert.Equal(route.ExpiresAt, e.CaptureExpiresAt));
        Assert.Equal((1, 2, 3), (events[0].AttemptCount, events[0].VerificationAttemptCount, events[0].PersistenceAttemptCount));
        Assert.Equal(0, events[1].AttemptCount);

        int Tick(DateTimeOffset instant) => (int)(instant - route.CreatedAt).TotalSeconds;
    }
}
