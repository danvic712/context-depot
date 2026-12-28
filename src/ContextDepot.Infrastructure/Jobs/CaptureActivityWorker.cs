using System.Security.Cryptography;
using ContextDepot.Application.ActivityRecords;
using System.Text.Json;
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
    private DateTimeOffset nextReport;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var failures = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var processed = await DrainAsync(stoppingToken);
                failures = 0;
                if (processed == 32) continue;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception error)
            {
                failures++;
                logger.LogWarning("Capture activity batch deferred ({Category}), consecutive failures {Count}",
                    error.GetType().Name, failures);
            }
            await Task.Delay(TimeSpan.FromSeconds(5 << Math.Min(failures, 5)), stoppingToken);
        }
    }

    private async Task<int> DrainAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextDepotDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var now = await SessionCaptureLocks.NowAsync(db, ct);
        var nanos = UnixNanoTime.FromUtc(now);
        if (now >= nextReport)
        {
            var queue = db.SpanEvents.Where(e => e.Name == CaptureLinks.Pending && e.EventIndex == 0);
            var report = await queue.GroupBy(e => e.Name).Select(g => new
            {
                Pending = g.LongCount(), OldestDue = g.Min(e => e.TimeUnixNano)
            }).SingleOrDefaultAsync(ct);
            if (report != null)
                logger.LogInformation("Capture activity pending {Pending}, oldest overdue seconds {Seconds}",
                    report.Pending, Math.Max(0, (nanos - report.OldestDue) / 1_000_000_000));
            nextReport = now.AddMinutes(1);
        }
        var items = await db.SpanEvents.FromSqlInterpolated($"""
            SELECT e.* FROM otel.span_events e
            WHERE name='context-depot.capture.pending' AND event_index=0 AND time_unix_nano <= {nanos}
            ORDER BY time_unix_nano,trace_id,span_id LIMIT 32 FOR UPDATE SKIP LOCKED
            """).AsNoTracking().Select(e => new
            {
                Item = e,
                // The activity_calls view casts the key to UUID before row-level validation.
                Parent = db.Spans.Where(x => x.TraceId == e.TraceId && x.SpanId == e.SpanId &&
                    x.Name == ActivityTelemetry.CallName && x.InstrumentationScope == ActivityTelemetry.Scope)
                    .Select(x => x.Attributes).FirstOrDefault()
            }).ToArrayAsync(ct);
        if (items.Length == 0) return 0;

        var anchors = items.Select(i => Resolve(links, i.Item, i.Parent)).ToArray();
        var targets = anchors.Select(a => a.Anchor).OfType<CaptureLocator>().Distinct().ToArray();
        var rows = targets.Length == 0 ? Array.Empty<CaptureReadRow>() :
            await CaptureRows.Archive(db, now, settings.CurrentValue.RetentionHours, targets).ToArrayAsync(ct);
        var next = new long[items.Length];
        var retries = new int[items.Length];
        var results = new string?[items.Length];
        for (var i = 0; i < items.Length; i++)
        {
            var (anchor, retryCount) = anchors[i];
            next[i] = nanos;
            if (anchor == null)
            {
                // A key ring can be temporarily unavailable after a restart.
                if (retryCount > 0)
                {
                    retries[i] = retryCount;
                    next[i] = UnixNanoTime.FromUtc(now.AddMinutes(Math.Min(60, 1 << Math.Min(6, retryCount))));
                    logger.LogWarning("Capture activity decryption deferred, retry {Count}", retryCount);
                }
                else
                {
                    results[i] = "[]";
                    logger.LogWarning("Discarded malformed capture activity anchor");
                }
                continue;
            }
            try
            {
                var row = Match(rows, anchor);
                if (row?.Waiting == true)
                    next[i] = UnixNanoTime.FromUtc(now.AddSeconds(anchor.Until <= now ? 120 : 15));
                else
                    results[i] = row == null ? "[]" : CaptureLinks.Snapshot(row.WorkspaceId, row.Conclusion());
            }
            catch (Exception ex) when (ex is InvalidOperationException or JsonException)
            {
                logger.LogWarning("Invalid capture result ({Category})", ex.GetType().Name);
                results[i] = "[]";
            }
        }
        var traces = items.Select(x => Convert.ToHexString(x.Item.TraceId)).ToArray();
        var spans = items.Select(x => Convert.ToHexString(x.Item.SpanId)).ToArray();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE otel.span_events e SET time_unix_nano=u.due,
              name=CASE WHEN u.result IS NULL THEN e.name ELSE 'context-depot.capture.final' END,
              attributes=CASE WHEN u.retries > 0 THEN
                jsonb_build_array(e.attributes->0, jsonb_build_object('key','retries',
                  'value',jsonb_build_object('stringValue',u.retries::text)))
                ELSE coalesce(u.result::jsonb,e.attributes) END
            FROM unnest({traces}::text[],{spans}::text[],{next}::bigint[],{results}::text[],{retries}::int[]) u(trace,span,due,result,retries)
            WHERE e.trace_id=decode(u.trace,'hex') AND e.span_id=decode(u.span,'hex')
              AND e.event_index=0 AND e.name='context-depot.capture.pending'
            """, ct);
        await tx.CommitAsync(ct);
        return items.Length;
    }

    internal static CaptureReadRow? Match(IEnumerable<CaptureReadRow> rows, CaptureLocator a) =>
        rows.SingleOrDefault(r => r.KeyId == a.Key && (a.Route ? r.RouteId == a.Id :
            r.RouteId == null && (r.UserId == a.Id || r.AssistantId == a.Id)));

    // Two minutes initially, then hourly after exponential backoff. Allow a week of actual
    // failed checks even if an outage started after the original capture retention window.
    internal const int MaxDecryptionRetries = 173;

    internal static (CaptureLocator? Anchor, int RetryCount) Resolve(CaptureLinks links, OtlpSpanEvent item, string? parent)
    {
        var retries = 0;
        try
        {
            if (parent == null || CaptureLinks.Value(parent, ActivityTelemetry.Tool) != "session_capture" ||
                !Guid.TryParse(CaptureLinks.Value(parent, ActivityTelemetry.KeyId), out var key) || key == Guid.Empty)
                return default;
            if (CaptureLinks.Value(item.Attributes, "retries") is { } count &&
                (!int.TryParse(count, out retries) || retries < 0)) return default;
            var anchor = links.FinalizationAnchor(item);
            return anchor != null && anchor.Key == key && anchor.Id != Guid.Empty && anchor.Until != default
                ? (anchor, 0) : default;
        }
        catch (CryptographicException)
        {
            return retries < MaxDecryptionRetries ? (null, retries + 1) : default;
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonException or KeyNotFoundException or FormatException)
        {
            return default;
        }
    }
}
