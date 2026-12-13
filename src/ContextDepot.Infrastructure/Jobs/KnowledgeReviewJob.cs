using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.Reviews;
using ContextDepot.Application.Reviews.Contracts;
using ContextDepot.Domain.Reviews;
using ContextDepot.Infrastructure.Access;
using ContextDepot.Infrastructure.AgentSessions;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextDepot.Infrastructure.Jobs;

/// <summary>Processes bounded, independently retryable turns without extending capture retention.</summary>
public sealed class KnowledgeReviewJob(IServiceScopeFactory scopes, TimeProvider clock, ILogger<KnowledgeReviewJob> logger) : IDisposable
{
    private readonly BackgroundJobExecutionGate gate = new(logger);

    [AutomaticRetry(Attempts = 0)]
    public Task ExecuteAsync(CancellationToken ct) => gate.RunAsync(RunAsync, ct);

    private async Task RunAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<WorkspaceAccessContext>().AllowInternalAccess();
        var db = services.GetRequiredService<ContextDepotDbContext>();
        var capture = services.GetRequiredService<ReviewCapture>();
        var repo = services.GetRequiredService<IReviewRepository>();
        var now = clock.GetUtcNow();
        var stale = await db.Set<ReviewIssue>().Include(x => x.Targets).ThenInclude(x => x.Context)
            .Where(x => (x.Status == "open" || x.Status == "snoozed") &&
                (x.EvidenceExpiresAt <= now || x.Targets.Any(t => t.Context.Status != Domain.Contexts.Enums.ContextStatus.Active ||
                    t.Context.ValidUntil <= now || t.Context.ExpiresAt <= now)))
            .OrderBy(x => x.Id).Take(100).ToArrayAsync(ct);
        foreach (var issue in stale)
        {
            issue.ObsoleteReason = ReviewPolicy.Obsolete(issue, now);
            issue.Status = "obsolete";
            issue.ClosedAt = now;
            issue.Version++;
        }
        await db.SaveChangesAsync(ct);
        await db.Set<ReviewIssue>().Where(x => x.UserEventId != null && x.EvidenceExpiresAt <= now)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UserEventId, (Guid?)null).SetProperty(x => x.CandidateIndices, (int[]?)null), ct);
        if (!capture.Enabled) return;
        var ids = await db.SessionCaptureEvents.Where(capture.WithinRetention(now)).Where(x => x.Status == "completed" && x.Phase == "user" &&
            x.ReviewBasis != null && x.ReviewCheckedAt == null && (x.ReviewRetryAt == null || x.ReviewRetryAt <= now))
            .OrderBy(x => x.ProcessedAt).ThenBy(x => x.Id).Take(50).Select(x => x.Id).ToArrayAsync(ct);
        foreach (var id in ids)
        {
            db.ChangeTracker.Clear();
            try
            {
                await repo.AtomicAsync(async () => { await capture.DiscoverAsync(id, repo, ct); return true; }, ct);
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning("Review discovery deferred for one capture.");
                await db.SessionCaptureEvents.Where(x => x.Id == id).ExecuteUpdateAsync(s =>
                    s.SetProperty(x => x.ReviewRetryAt, now.AddMinutes(5)), ct);
            }
        }
    }

    public void Dispose() => gate.Dispose();
}
