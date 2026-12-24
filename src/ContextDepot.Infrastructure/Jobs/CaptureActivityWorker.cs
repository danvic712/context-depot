using ContextDepot.Application.AgentSessions;
using ContextDepot.Domain.Telemetry;
using ContextDepot.Infrastructure.ActivityRecords;
using ContextDepot.Infrastructure.AgentSessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ContextDepot.Infrastructure.Jobs;

/// <summary>Resolves only local pending events. The independent transaction never blocks capture writes.</summary>
internal sealed class CaptureActivityWorker(IServiceScopeFactory scopes, CaptureLinks links,
    IOptionsMonitor<SessionCaptureOptions> settings, ILogger<CaptureActivityWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (await DrainAsync(stoppingToken) == 32) continue;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception) { logger.LogWarning("Capture activity finalization deferred"); }
            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        }
    }

    private async Task<int> DrainAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextDepotDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var now = await SessionCaptureLocks.NowAsync(db, ct);
        var nanos = UnixNanoTime.FromUtc(now);
        var items = await db.SpanEvents.FromSqlInterpolated($"""
            SELECT e.* FROM otel.span_events e
            WHERE name='context-depot.capture.pending' AND event_index=0 AND time_unix_nano <= {nanos}
            ORDER BY time_unix_nano,trace_id,span_id LIMIT 32 FOR UPDATE SKIP LOCKED
            """).AsNoTracking().ToArrayAsync(ct);
        foreach (var item in items)
        {
            var a = links.FinalizationAnchor(item);
            var parent = await db.Set<ActivitySpanRead>().SingleOrDefaultAsync(x => x.TraceId == item.TraceId &&
                x.SpanId == item.SpanId && x.ToolName == "session_capture", ct);
            var row = a != null && parent?.AccessKeyId == a.Key
                ? await CaptureRows.Query(db, now, settings.CurrentValue.RetentionHours, a, archive: true).SingleOrDefaultAsync(ct)
                : null;
            var pending = row?.Waiting == true;
            if (row is null)
                logger.LogWarning("Capture activity finalized without a visible source");
            var attributes = pending ? item.Attributes : row == null ? "[]" : CaptureLinks.Snapshot(row.WorkspaceId, row.Conclusion());
            var name = pending ? CaptureLinks.Pending : CaptureLinks.Final;
            var next = pending ? UnixNanoTime.FromUtc(now.AddSeconds(a!.Until <= now ? 120 : 15)) : nanos;
            await db.SpanEvents.Where(e => e.TraceId == item.TraceId && e.SpanId == item.SpanId &&
                    e.EventIndex == 0 && e.Name == CaptureLinks.Pending)
                .ExecuteUpdateAsync(set => set.SetProperty(e => e.TimeUnixNano, next)
                    .SetProperty(e => e.Name, name).SetProperty(e => e.Attributes, attributes), ct);
        }
        await tx.CommitAsync(ct);
        return items.Length;
    }
}
