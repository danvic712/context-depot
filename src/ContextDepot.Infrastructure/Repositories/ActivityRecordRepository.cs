using System.Data;
using System.Text.Json;
using ContextDepot.Application.ActivityRecords.Contracts;
using ContextDepot.Application.ActivityRecords;
using ContextDepot.Application.Shared.Runtime.Contracts;
using ContextDepot.Domain.ActivityRecords;
using ContextDepot.Domain.Telemetry;
using ContextDepot.Infrastructure.ActivityRecords;
using ContextDepot.Infrastructure.Telemetry;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ContextDepot.Infrastructure.Repositories;

internal sealed class ActivityRecordRepository(ContextDepotDbContext db, IIdGenerator idGenerator, CaptureLinks links)
    : IActivityRecordRepository
{
    private const int MaxAttempts = 3;
    private const string DailyDimensionsIndex = "ux_knowledge_daily_dimensions";

    public Task<bool> WriteAsync(OtlpSpan span, CancellationToken cancellationToken) =>
        RetryAsync(() => WriteOnceAsync(span, cancellationToken), cancellationToken);

    public Task<bool> WriteCaptureAsync(OtlpSpan span, Guid keyId, Application.AgentSessions.Dtos.SessionCaptureReceipt receipt, CancellationToken cancellationToken)
    {
        OtlpSpan local;
        try { local = links.Local(span, keyId, receipt); }
        catch (System.Security.Cryptography.CryptographicException) { local = span; }
        return WriteAsync(local, cancellationToken);
    }

    public Task RebuildDayAsync(DateOnly utcDay, CancellationToken cancellationToken) =>
        RetryAsync(() => RebuildOnceAsync(utcDay, cancellationToken), cancellationToken);

    private async Task<bool> WriteOnceAsync(OtlpSpan span, CancellationToken cancellationToken)
    {
        // Both writers and rebuilds participate in SSI so a rebuild cannot overwrite a concurrent increment.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var totals = new Dictionary<DailyKey, DailyTotal>();
        using var attributes = JsonDocument.Parse(span.Attributes);
        var tool = attributes.RootElement.EnumerateArray().Single(item => item.GetProperty("key").GetString() == ActivityTelemetry.Tool)
            .GetProperty("value").GetProperty("stringValue").GetString()!;
        foreach (var evt in span.Events)
            if (evt.Name == ActivityTelemetry.ReturnedName) Accumulate(totals, ActivityEventRead.FromEvent(evt, tool));

        var staged = false;
        var changed = new List<KnowledgeDaily>(totals.Count);
        try
        {
            if (!await new OtlpSpanStore(db).StageAsync(span, cancellationToken)) return false;
            staged = true;
            if (totals.Count != 0)
            {
                var days = totals.Keys.Select(key => key.UtcDay).Distinct().ToArray();
                var workspaceIds = totals.Keys.Select(key => key.WorkspaceId).Distinct().ToArray();
                var knowledgeIds = totals.Keys.Select(key => key.KnowledgeId).Distinct().ToArray();
                var existing = await db.KnowledgeDaily.AsNoTracking()
                    .Where(row => days.Contains(row.UtcDay) && workspaceIds.Contains(row.WorkspaceId) &&
                        knowledgeIds.Contains(row.KnowledgeId) && row.ToolName == tool)
                    .ToDictionaryAsync(DailyKey.FromRow, cancellationToken);

                foreach (var (key, total) in totals)
                {
                    if (existing.TryGetValue(key, out var row))
                    {
                        changed.Add(row);
                        db.KnowledgeDaily.Attach(row);
                        row.ServedCount = checked(row.ServedCount + total.Count);
                        if (total.LastServedAtUnixNano > row.LastServedAtUnixNano)
                            row.LastServedAtUnixNano = total.LastServedAtUnixNano;
                    }
                    else
                    {
                        row = CreateRow(key, total);
                        changed.Add(row);
                        db.KnowledgeDaily.Add(row);
                    }
                }
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        }
        finally
        {
            // A retry must start with a clean snapshot and no entities from the rolled-back attempt.
            if (staged)
            {
                foreach (var evt in span.Events) db.Entry(evt).State = EntityState.Detached;
                db.Entry(span).State = EntityState.Detached;
            }
            foreach (var row in changed)
                db.Entry(row).State = EntityState.Detached;
        }
    }

    private async Task<bool> RebuildOnceAsync(DateOnly utcDay, CancellationToken cancellationToken)
    {
        var dayStart = UnixNanoTime.Bound(new DateTimeOffset(utcDay.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)));
        var nextDay = utcDay == DateOnly.MaxValue ? long.MaxValue :
            UnixNanoTime.Bound(new DateTimeOffset(utcDay.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)));
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var facts = db.Set<ActivityEventRead>().AsNoTracking()
            .Where(evt => evt.TimeUnixNano >= dayStart && evt.TimeUnixNano < nextDay);
        var totals = new Dictionary<DailyKey, DailyTotal>();
        // Stream one day's facts; retain only grouped dimensions, not a list of all deliveries or version buckets.
        await foreach (var fact in facts.AsAsyncEnumerable().WithCancellation(cancellationToken))
        {
            Accumulate(totals, fact);
        }

        await db.KnowledgeDaily.Where(row => row.UtcDay == utcDay).ExecuteDeleteAsync(cancellationToken);
        var rows = totals.Select(pair => CreateRow(pair.Key, pair.Value)).ToArray();
        try
        {
            db.KnowledgeDaily.AddRange(rows);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        }
        finally
        {
            foreach (var row in rows)
                db.Entry(row).State = EntityState.Detached;
        }
    }

    private static void Accumulate(Dictionary<DailyKey, DailyTotal> totals, ActivityEventRead fact)
    {
        var key = new DailyKey(DateOnly.FromDateTime(UnixNanoTime.ToUtc(fact.TimeUnixNano).UtcDateTime), Guid.Parse(fact.WorkspaceId),
            fact.KnowledgeKind, Guid.Parse(fact.KnowledgeId), ActivityAggregateLevel.Overall.ToCode(),
            ActivityCodes.AllVersions, fact.ToolName, fact.Presentation);
        Add(key);
        foreach (var bucket in fact.VersionBuckets.Distinct())
        {
            Add(key with { AggregateLevel = ActivityAggregateLevel.Version.ToCode(), VersionBucket = bucket });
        }

        void Add(DailyKey dimension)
        {
            totals[dimension] = totals.TryGetValue(dimension, out var total)
                ? new(checked(total.Count + 1), total.LastServedAtUnixNano > fact.TimeUnixNano ? total.LastServedAtUnixNano : fact.TimeUnixNano)
                : new(1, fact.TimeUnixNano);
        }
    }

    private KnowledgeDaily CreateRow(DailyKey key, DailyTotal total) => new()
    {
        Id = idGenerator.NewId(),
        UtcDay = key.UtcDay,
        WorkspaceId = key.WorkspaceId,
        ContentKind = key.ContentKind,
        KnowledgeId = key.KnowledgeId,
        AggregateLevel = key.AggregateLevel,
        VersionBucket = key.VersionBucket,
        ToolName = key.ToolName,
        Presentation = key.Presentation,
        ServedCount = total.Count,
        LastServedAtUnixNano = total.LastServedAtUnixNano
    };

    private static async Task<bool> RetryAsync(Func<Task<bool>> operation, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await operation();
            }
            catch (Exception error) when (attempt < MaxAttempts && IsConcurrentWrite(error))
            {
                cancellationToken.ThrowIfCancellationRequested();
            }
        }
    }

    private static bool IsConcurrentWrite(Exception error) => GetPostgresError(error) is
        { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected } or
        { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: DailyDimensionsIndex or OtlpSpanStore.PrimaryKey };

    private static PostgresException? GetPostgresError(Exception error) => error switch
    {
        PostgresException postgres => postgres,
        DbUpdateException or InvalidOperationException when error.InnerException is { } inner => GetPostgresError(inner),
        _ => null
    };

    private readonly record struct DailyKey(DateOnly UtcDay, Guid WorkspaceId, string ContentKind, Guid KnowledgeId,
        string AggregateLevel, string VersionBucket, string ToolName, string Presentation)
    {
        public static DailyKey FromRow(KnowledgeDaily row) => new(row.UtcDay, row.WorkspaceId, row.ContentKind,
            row.KnowledgeId, row.AggregateLevel, row.VersionBucket, row.ToolName, row.Presentation);
    }

    private readonly record struct DailyTotal(long Count, long LastServedAtUnixNano);
}
