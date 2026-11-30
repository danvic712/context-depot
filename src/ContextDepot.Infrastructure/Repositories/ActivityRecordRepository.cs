using System.Data;
using ContextDepot.Application.ActivityRecords.Contracts;
using ContextDepot.Application.ActivityRecords.Dtos;
using ContextDepot.Application.Shared.Runtime.Contracts;
using ContextDepot.Domain.ActivityRecords;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ContextDepot.Infrastructure.Repositories;

internal sealed class ActivityRecordRepository(ContextDepotDbContext db, IIdGenerator idGenerator)
    : IActivityRecordRepository
{
    private const int MaxAttempts = 3;
    private const string CallPrimaryKey = "pk_agent_calls";
    private const string DailyDimensionsIndex = "ux_daily_statistics_dimensions";

    public async Task WriteAsync(ActivityCall call, IReadOnlyList<ActivityDelivery> deliveries, CancellationToken cancellationToken)
    {
        try
        {
            await RetryAsync(() => WriteOnceAsync(call, deliveries, cancellationToken), cancellationToken);
        }
        catch (DbUpdateException error) when (!cancellationToken.IsCancellationRequested &&
            GetPostgresError(error) is { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: CallPrimaryKey })
        {
            // A concurrent transaction already committed this CallId and all of its facts and totals.
        }
    }

    public Task RebuildDayAsync(DateOnly utcDay, CancellationToken cancellationToken) =>
        RetryAsync(() => RebuildOnceAsync(utcDay, cancellationToken), cancellationToken);

    private async Task WriteOnceAsync(ActivityCall call, IReadOnlyList<ActivityDelivery> deliveries, CancellationToken cancellationToken)
    {
        // Both writers and rebuilds participate in SSI: a replacement based on an old fact
        // snapshot cannot commit over a concurrent writer's changes to the same day's totals.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        if (await db.AgentCalls.AnyAsync(row => row.Id == call.Id, cancellationToken))
        {
            return;
        }

        var callRow = new AgentCall
        {
            Id = call.Id,
            AccessKeyId = call.AccessKeyId,
            AgentSource = call.AgentSource,
            ToolName = call.ToolName,
            StartedAt = call.StartedAt,
            DurationMs = call.DurationMs,
            Outcome = call.Outcome.ToCode(),
            ErrorCategory = call.ErrorCategory?.ToCode()
        };
        var facts = deliveries.Select(delivery => new KnowledgeDeliveryRecord
        {
            Id = delivery.Id,
            CallId = delivery.CallId,
            WorkspaceId = delivery.WorkspaceId,
            ContextItemId = delivery.ContextItemId,
            DocumentId = delivery.DocumentId,
            Presentation = delivery.Presentation.ToCode(),
            ServedAt = delivery.ServedAt,
            VersionBuckets = delivery.VersionBuckets
        }).ToArray();
        var totals = new Dictionary<DailyKey, DailyTotal>();
        foreach (var fact in facts)
        {
            Accumulate(totals, fact, call.ToolName);
        }

        var changed = new List<DailyStatistic>(totals.Count);
        try
        {
            db.AgentCalls.Add(callRow);
            db.KnowledgeDeliveries.AddRange(facts);
            if (totals.Count != 0)
            {
                var days = totals.Keys.Select(key => key.UtcDay).Distinct().ToArray();
                var workspaceIds = totals.Keys.Select(key => key.WorkspaceId).Distinct().ToArray();
                var knowledgeIds = totals.Keys.Select(key => key.KnowledgeId).Distinct().ToArray();
                var existing = await db.DailyStatistics.AsNoTracking()
                    .Where(row => days.Contains(row.UtcDay) && workspaceIds.Contains(row.WorkspaceId) &&
                        knowledgeIds.Contains(row.KnowledgeId) && row.ToolName == call.ToolName)
                    .ToDictionaryAsync(DailyKey.FromRow, cancellationToken);

                foreach (var (key, total) in totals)
                {
                    if (existing.TryGetValue(key, out var row))
                    {
                        changed.Add(row);
                        db.DailyStatistics.Attach(row);
                        row.ServedCount = checked(row.ServedCount + total.Count);
                        if (total.LastServedAt > row.LastServedAt)
                            row.LastServedAt = total.LastServedAt;
                    }
                    else
                    {
                        row = CreateRow(key, total);
                        changed.Add(row);
                        db.DailyStatistics.Add(row);
                    }
                }
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        finally
        {
            // A retry must start with a clean snapshot and no entities from the rolled-back attempt.
            db.Entry(callRow).State = EntityState.Detached;
            foreach (var fact in facts)
                db.Entry(fact).State = EntityState.Detached;
            foreach (var row in changed)
                db.Entry(row).State = EntityState.Detached;
        }
    }

    private async Task RebuildOnceAsync(DateOnly utcDay, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var dayStart = new DateTimeOffset(utcDay.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        var nextDayStart = dayStart.AddDays(1);
        var facts = from delivery in db.KnowledgeDeliveries.AsNoTracking()
                    join call in db.AgentCalls on delivery.CallId equals call.Id
                    where delivery.ServedAt >= dayStart && delivery.ServedAt < nextDayStart
                    select new { Delivery = delivery, call.ToolName };
        var totals = new Dictionary<DailyKey, DailyTotal>();
        // Stream one day's facts; retain only grouped dimensions, not a list of all deliveries or version buckets.
        await foreach (var fact in facts.AsAsyncEnumerable().WithCancellation(cancellationToken))
        {
            Accumulate(totals, fact.Delivery, fact.ToolName);
        }

        await db.DailyStatistics.Where(row => row.UtcDay == utcDay).ExecuteDeleteAsync(cancellationToken);
        var rows = totals.Select(pair => CreateRow(pair.Key, pair.Value)).ToArray();
        try
        {
            db.DailyStatistics.AddRange(rows);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        finally
        {
            foreach (var row in rows)
                db.Entry(row).State = EntityState.Detached;
        }
    }

    private static void Accumulate(Dictionary<DailyKey, DailyTotal> totals, KnowledgeDeliveryRecord fact, string toolName)
    {
        var knowledgeId = (fact.ContextItemId ?? fact.DocumentId).GetValueOrDefault();
        var key = new DailyKey(DateOnly.FromDateTime(fact.ServedAt.UtcDateTime), fact.WorkspaceId,
            (fact.ContextItemId.HasValue ? ActivityContentKind.Context : ActivityContentKind.Document).ToCode(),
            knowledgeId, ActivityAggregateLevel.Overall.ToCode(),
            ActivityCodes.AllVersions, toolName, fact.Presentation);
        Add(key);
        foreach (var bucket in fact.VersionBuckets.Distinct())
        {
            Add(key with { AggregateLevel = ActivityAggregateLevel.Version.ToCode(), VersionBucket = bucket });
        }

        void Add(DailyKey dimension)
        {
            totals[dimension] = totals.TryGetValue(dimension, out var total)
                ? new(checked(total.Count + 1), total.LastServedAt > fact.ServedAt ? total.LastServedAt : fact.ServedAt)
                : new(1, fact.ServedAt);
        }
    }

    private DailyStatistic CreateRow(DailyKey key, DailyTotal total) => new()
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
        LastServedAt = total.LastServedAt
    };

    private static async Task RetryAsync(Func<Task> operation, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await operation();
                return;
            }
            catch (Exception error) when (attempt < MaxAttempts && IsConcurrentWrite(error))
            {
                cancellationToken.ThrowIfCancellationRequested();
            }
        }
    }

    private static bool IsConcurrentWrite(Exception error) => GetPostgresError(error) is
        { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected } or
        { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: DailyDimensionsIndex };

    private static PostgresException? GetPostgresError(Exception error) => error switch
    {
        PostgresException postgres => postgres,
        DbUpdateException or InvalidOperationException when error.InnerException is { } inner => GetPostgresError(inner),
        _ => null
    };

    private readonly record struct DailyKey(DateOnly UtcDay, Guid WorkspaceId, string ContentKind, Guid KnowledgeId,
        string AggregateLevel, string VersionBucket, string ToolName, string Presentation)
    {
        public static DailyKey FromRow(DailyStatistic row) => new(row.UtcDay, row.WorkspaceId, row.ContentKind,
            row.KnowledgeId, row.AggregateLevel, row.VersionBucket, row.ToolName, row.Presentation);
    }

    private readonly record struct DailyTotal(long Count, DateTimeOffset LastServedAt);
}
