using System.Data;
using ContextDepot.Application.ActivityRecords.Contracts;
using ContextDepot.Application.ActivityRecords.Dtos;
using ContextDepot.Application.Documents.Contracts;
using ContextDepot.Application.Shared.Dtos;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Domain.ActivityRecords;
using ContextDepot.Domain.Settings;
using ContextDepot.Domain.Telemetry;
using ContextDepot.Infrastructure.ActivityRecords;
using ContextDepot.Infrastructure.Exceptions;
using ContextDepot.Infrastructure.RuntimeConfiguration;
using Microsoft.EntityFrameworkCore;

namespace ContextDepot.Infrastructure.Repositories;

/// <summary>Reads activity history and its current display metadata from PostgreSQL.</summary>
public sealed class ActivityQueryRepository(ContextDepotDbContext db, VisibleWorkspaceTopologyProvider workspaces,
    IMarkdownStore markdownStore, TimeProvider timeProvider)
    : IActivityQueryRepository
{
    private IQueryable<ActivitySpanRead> Calls => db.Set<ActivitySpanRead>().AsNoTracking();
    private IQueryable<ActivityEventRead> Deliveries => db.Set<ActivityEventRead>().AsNoTracking();

    /// <inheritdoc />
    public Task<(ActivityPage<AgentCallSummary> Page, ActivityWindow Window, ActivityCoverageEvidence Evidence)> ListCallsAsync(
        AgentCallQuery query, CancellationToken cancellationToken) => InSnapshotAsync(async () =>
    {
        var window = await ResolveWindowAsync(query.Dates, cancellationToken);
        var end = UnixNanoTime.Bound(window.ObservedTo);
        var interval = Calls.Where(row => row.StartTimeUnixNano >= UnixNanoTime.Bound(window.From) && row.StartTimeUnixNano < end);
        var observed = interval;
        var filtered = interval;
        if (query.Knowledge is { } scope)
        {
            var knowledge = await FindKnowledgeAsync(scope.Type, scope.Id, cancellationToken)
                ?? throw new ContextDepotApplicationException(scope.Type == ActivityContentKind.Context
                    ? ApplicationErrorCodes.ContextNotFound : ApplicationErrorCodes.DocumentNotFound);
            // Dates select call starts; an already observed return may have crossed a UTC day boundary.
            var asOf = UnixNanoTime.Bound(window.AsOf);
            var scoped = ScopeDeliveries(Deliveries.Where(row => row.TimeUnixNano < asOf), knowledge);
            // As in knowledge statistics, coverage observes the scope before version and other filters.
            observed = WithReturnedEvent(interval, scoped);
            filtered = scope.Version == ActivityCodes.AllVersions ? observed : WithReturnedEvent(interval, FilterVersion(scoped, scope.Version));
        }
        if (query.AccessKeyId is { } keyId) filtered = filtered.Where(row => row.AccessKeyId == keyId);
        if (query.AgentSource is { } agentSource)
            filtered = agentSource == ActivityCodes.UnknownSource
                ? filtered.Where(row => row.AgentSource == null)
                : filtered.Where(row => row.AgentSource == agentSource);
        if (query.ToolName is { } toolName) filtered = filtered.Where(row => row.ToolName == toolName);
        if (query.Outcome is { } outcome)
        {
            var outcomeCode = outcome.ToCode();
            filtered = filtered.Where(row => row.Outcome == outcomeCode);
        }

        var total = await filtered.LongCountAsync(cancellationToken);
        var rows = await filtered.OrderByDescending(row => row.StartTimeUnixNano)
            .ThenByDescending(row => row.TraceId).ThenByDescending(row => row.SpanId)
            .Skip(Offset(query.Pagination)).Take(query.Pagination.PageSize)
            .Select(row => new { Call = row, Label = db.AccessKeys.Where(key => key.Id == row.AccessKeyId)
                .Select(key => key.Name).FirstOrDefault() }).ToArrayAsync(cancellationToken);
        var page = rows.Select(item => new AgentCallSummary(SpanIdentity.Format(item.Call.TraceId), SpanIdentity.Format(item.Call.SpanId),
            UnixNanoTime.ToUtc(item.Call.StartTimeUnixNano), DurationMs(item.Call), item.Call.ToolName, item.Call.Outcome,
            item.Call.AgentSource, new(item.Call.AccessKeyId, item.Label))).ToArray();
        var evidence = await ReadCoverageAsync(window, observed.Select(row => row.StartTimeUnixNano), cancellationToken);
        return (new ActivityPage<AgentCallSummary>(page, total, query.Pagination.Page, query.Pagination.PageSize), window, evidence);
    }, cancellationToken);

    /// <inheritdoc />
    public Task<AgentCallDetail?> FindCallAsync(SpanIdentity identity, CancellationToken cancellationToken) =>
        ActivityDatabaseFailure.ExecuteAsync<AgentCallDetail?>(async () =>
        {
            var item = await Calls.Where(row => row.TraceId == identity.TraceId && row.SpanId == identity.SpanId)
                .Select(row => new { Call = row, Label = db.AccessKeys.Where(key => key.Id == row.AccessKeyId)
                    .Select(key => key.Name).FirstOrDefault() }).SingleOrDefaultAsync(cancellationToken);
            if (item is null) return null;
            var call = item.Call;
            return new(SpanIdentity.Format(call.TraceId), SpanIdentity.Format(call.SpanId), UnixNanoTime.ToUtc(call.StartTimeUnixNano),
                DurationMs(call), call.ToolName, call.Outcome, call.AgentSource, new(call.AccessKeyId, item.Label), call.ErrorCategory);
        }, cancellationToken);

    /// <inheritdoc />
    public Task<ActivityPage<KnowledgeDelivery>?> ListCallDeliveriesAsync(SpanIdentity identity, PaginationQuery pagination,
        CancellationToken cancellationToken) => InSnapshotAsync<ActivityPage<KnowledgeDelivery>?>(async () =>
    {
        if (!await Calls.AnyAsync(row => row.TraceId == identity.TraceId && row.SpanId == identity.SpanId, cancellationToken)) return null;
        return await ReadDeliveryPageAsync(Deliveries.Where(row => row.TraceId == identity.TraceId && row.SpanId == identity.SpanId), pagination, cancellationToken);
    }, cancellationToken);

    /// <inheritdoc />
    public Task<ActivityKnowledgeRead?> ReadKnowledgeAsync(KnowledgeActivityQuery query, bool includeStatistics,
        CancellationToken cancellationToken) => InSnapshotAsync<ActivityKnowledgeRead?>(async () =>
    {
        var window = await ResolveWindowAsync(query.Dates, cancellationToken);
        var knowledge = await FindKnowledgeAsync(query.Type, query.Id, cancellationToken);
        if (knowledge is null) return null;
        var workspaceId = knowledge.Workspace.Id;
        var end = UnixNanoTime.Bound(window.ObservedTo);
        var interval = Deliveries.Where(row => row.TimeUnixNano >= UnixNanoTime.Bound(window.From) && row.TimeUnixNano < end);
        var scoped = ScopeDeliveries(interval, knowledge);
        var filtered = FilterVersion(scoped, query.Version);

        var evidence = await ReadCoverageAsync(window, scoped.Select(row => row.TimeUnixNano), cancellationToken);
        var (totals, versions) = includeStatistics && window.From < window.ObservedTo
            ? await ReadStatisticsAsync(query, workspaceId, window, scoped, filtered, cancellationToken)
            : (Array.Empty<ActivityDeliveryTotal>(), Array.Empty<ActivityVersion>());
        var page = await ReadDeliveryPageAsync(filtered, query.Pagination, cancellationToken, knowledge);
        return new(knowledge, page, window, evidence, totals, versions);
    }, cancellationToken);

    private async Task<(ActivityDeliveryTotal[] Totals, ActivityVersion[] Versions)> ReadStatisticsAsync(
        KnowledgeActivityQuery query, Guid workspaceId, ActivityWindow window,
        IQueryable<ActivityEventRead> scoped, IQueryable<ActivityEventRead> filtered,
        CancellationToken cancellationToken)
    {
        var contentKind = query.Type.ToCode();
        var cutoff = window.ObservedTo.UtcDateTime;
        var cutoffDay = DateOnly.FromDateTime(cutoff);
        var hasPartialDay = cutoff.TimeOfDay != TimeSpan.Zero;
        var cutoffDayStart = UnixNanoTime.Bound(new DateTimeOffset(cutoff.Date, TimeSpan.Zero));
        var end = UnixNanoTime.Bound(window.ObservedTo);
        var daily = db.Set<KnowledgeDaily>().AsNoTracking().Where(row => row.WorkspaceId == workspaceId &&
            row.ContentKind == contentKind && row.KnowledgeId == query.Id && row.UtcDay >= window.FromDay &&
            (row.UtcDay < cutoffDay || (hasPartialDay && row.UtcDay == cutoffDay)));
        // A daily bucket cannot be trimmed by its max timestamp. If the last day contains later facts,
        // read just that day's bounded facts instead, keeping the daily rollups for all other days.
        var rebuildLastDay = hasPartialDay && await daily.AnyAsync(row =>
            row.UtcDay == cutoffDay && row.LastServedAtUnixNano >= end, cancellationToken);
        if (rebuildLastDay) daily = daily.Where(row => row.UtcDay < cutoffDay);

        var level = (query.Version == ActivityCodes.AllVersions ? ActivityAggregateLevel.Overall : ActivityAggregateLevel.Version).ToCode();
        var rollups = await daily.Where(row => row.AggregateLevel == level && row.VersionBucket == query.Version)
            .GroupBy(row => new { row.ToolName, row.Presentation })
            .Select(group => new { group.Key.ToolName, group.Key.Presentation, Count = group.Sum(row => row.ServedCount),
                Last = group.Max(row => row.LastServedAtUnixNano) }).ToArrayAsync(cancellationToken);
        if (rebuildLastDay)
        {
            var lastDayTotals = await filtered.Where(row => row.TimeUnixNano >= cutoffDayStart)
                .GroupBy(row => new { row.ToolName, row.Presentation })
                .Select(group => new { group.Key.ToolName, group.Key.Presentation, Count = group.LongCount(),
                    Last = group.Max(row => row.TimeUnixNano) }).ToArrayAsync(cancellationToken);
            rollups = rollups.Concat(lastDayTotals).GroupBy(row => (row.ToolName, row.Presentation))
                .Select(group => new { group.Key.ToolName, group.Key.Presentation, Count = group.Sum(row => row.Count),
                    Last = group.Max(row => row.Last) }).ToArray();
        }
        var totals = rollups.Select(row => new ActivityDeliveryTotal(row.ToolName, row.Presentation, row.Count, UnixNanoTime.ToUtc(row.Last))).ToArray();

        if (query.Type != ActivityContentKind.Document) return (totals, []);
        var versionLevel = ActivityAggregateLevel.Version.ToCode();
        var buckets = await daily.Where(row => row.AggregateLevel == versionLevel)
            .GroupBy(row => row.VersionBucket)
            .Select(group => new { Bucket = group.Key, LastServedAt = group.Max(row => row.LastServedAtUnixNano) })
            .ToArrayAsync(cancellationToken);
        if (rebuildLastDay)
        {
            // Group identical version arrays in SQL before expanding them into version choices.
            var recent = await scoped.Where(row => row.TimeUnixNano >= cutoffDayStart).GroupBy(row => row.VersionBuckets)
                .Select(group => new { Buckets = group.Key, LastServedAt = group.Max(row => row.TimeUnixNano) })
                .ToArrayAsync(cancellationToken);
            buckets = buckets.Concat(recent.SelectMany(row => row.Buckets.Select(bucket => new { Bucket = bucket, row.LastServedAt })))
                .GroupBy(row => row.Bucket, StringComparer.Ordinal)
                .Select(group => new { Bucket = group.Key, LastServedAt = group.Max(row => row.LastServedAt) }).ToArray();
        }
        return (totals, buckets.OrderByDescending(row => row.LastServedAt).ThenBy(row => row.Bucket, StringComparer.Ordinal)
            .Select(row => ToVersion(row.Bucket)).ToArray());
    }

    private static IQueryable<ActivitySpanRead> WithReturnedEvent(IQueryable<ActivitySpanRead> calls,
        IQueryable<ActivityEventRead> deliveries) =>
        calls.Where(call => deliveries.Any(row => row.TraceId == call.TraceId && row.SpanId == call.SpanId));

    private static IQueryable<ActivityEventRead> ScopeDeliveries(IQueryable<ActivityEventRead> deliveries, ActivityKnowledge knowledge)
    {
        var workspace = knowledge.Workspace.Id.ToString();
        var id = knowledge.Id.ToString();
        return deliveries.Where(row => row.WorkspaceId == workspace && row.KnowledgeKind == knowledge.Type && row.KnowledgeId == id);
    }

    private static IQueryable<ActivityEventRead> FilterVersion(IQueryable<ActivityEventRead> deliveries, string version) =>
        version == ActivityCodes.AllVersions ? deliveries : deliveries.Where(row => row.VersionBuckets.Contains(version));

    private async Task<ActivityKnowledge?> FindKnowledgeAsync(ActivityContentKind type, Guid id, CancellationToken cancellationToken)
    {
        var metadata = type == ActivityContentKind.Context
            ? await db.ContextItems.AsNoTracking().Where(row => row.Id == id)
                .Select(row => new KnowledgeMetadata(row.Id, row.WorkspaceId, row.Title, null)).SingleOrDefaultAsync(cancellationToken)
            : await db.Documents.AsNoTracking().Where(row => row.Id == id)
                .Select(row => new KnowledgeMetadata(row.Id, row.WorkspaceId, row.Title, row.Path)).SingleOrDefaultAsync(cancellationToken);
        if (metadata is null) return null;
        var tree = await workspaces.ReadAsync(cancellationToken);
        var workspace = tree.Workspaces.SingleOrDefault(row => row.Id == metadata.WorkspaceId);
        if (workspace is null || (metadata.DocumentPath is { } path &&
            !await markdownStore.ExistsAsync(workspace.StoragePath + "/" + path, cancellationToken))) return null;
        return new(type.ToCode(), metadata.Id, metadata.Title,
            new(workspace.Id, tree.Topology.Paths[workspace.Id], workspace.Name));
    }

    private sealed record KnowledgeMetadata(Guid Id, Guid WorkspaceId, string? Title, string? DocumentPath);

    private async Task<ActivityPage<KnowledgeDelivery>> ReadDeliveryPageAsync(IQueryable<ActivityEventRead> filtered,
        PaginationQuery pagination, CancellationToken cancellationToken, ActivityKnowledge? known = null)
    {
        var total = await filtered.LongCountAsync(cancellationToken);
        var rows = await filtered.OrderByDescending(row => row.TimeUnixNano).ThenByDescending(row => row.TraceId)
            .ThenByDescending(row => row.SpanId).ThenByDescending(row => row.EventIndex)
            .Skip(Offset(pagination)).Take(pagination.PageSize).ToArrayAsync(cancellationToken);
        if (rows.Length == 0) return new([], total, pagination.Page, pagination.PageSize);

        var keys = rows.Select(row => (Type: row.KnowledgeKind, Id: Guid.Parse(row.KnowledgeId), WorkspaceId: Guid.Parse(row.WorkspaceId))).ToArray();
        var metadata = known is null ? await ReadDeliveryMetadataAsync(keys, cancellationToken) : [];
        var items = rows.Select((row, index) => new KnowledgeDelivery(SpanIdentity.Format(row.TraceId), SpanIdentity.Format(row.SpanId),
            row.EventIndex, UnixNanoTime.ToUtc(row.TimeUnixNano), row.ToolName, row.Presentation,
            known ?? metadata[keys[index]], row.VersionBuckets.Order(StringComparer.Ordinal).Select(ToVersion).ToArray())).ToArray();
        return new(items, total, pagination.Page, pagination.PageSize);
    }

    private async Task<Dictionary<(string Type, Guid Id, Guid WorkspaceId), ActivityKnowledge>> ReadDeliveryMetadataAsync(
        IReadOnlyList<(string Type, Guid Id, Guid WorkspaceId)> keys, CancellationToken cancellationToken)
    {
        var contextIds = keys.Where(key => key.Type == ActivityContentKind.Context.ToCode()).Select(key => key.Id).Distinct().ToArray();
        var documentIds = keys.Where(key => key.Type == ActivityContentKind.Document.ToCode()).Select(key => key.Id).Distinct().ToArray();
        var contexts = contextIds.Length == 0 ? [] : await db.ContextItems.AsNoTracking().Where(row => contextIds.Contains(row.Id))
            .Select(row => new KnowledgeMetadata(row.Id, row.WorkspaceId, row.Title, null)).ToArrayAsync(cancellationToken);
        var documents = documentIds.Length == 0 ? [] : await db.Documents.AsNoTracking().Where(row => documentIds.Contains(row.Id))
            .Select(row => new KnowledgeMetadata(row.Id, row.WorkspaceId, row.Title, row.Path)).ToArrayAsync(cancellationToken);
        var tree = await workspaces.ReadAsync(cancellationToken);
        var workspaceById = tree.Workspaces.ToDictionary(row => row.Id);
        var titles = contexts.ToDictionary(row => (ActivityContentKind.Context.ToCode(), row.Id, row.WorkspaceId), row => row.Title);
        var documentReferences = keys.Where(key => key.Type == ActivityContentKind.Document.ToCode()).Select(key => (key.Id, key.WorkspaceId)).ToHashSet();
        foreach (var document in documents)
        {
            if (document.Title is not null && workspaceById.TryGetValue(document.WorkspaceId, out var workspace) &&
                documentReferences.Contains((document.Id, document.WorkspaceId)) &&
                await markdownStore.ExistsAsync(workspace.StoragePath + "/" + document.DocumentPath, cancellationToken))
                titles.Add((ActivityContentKind.Document.ToCode(), document.Id, document.WorkspaceId), document.Title);
        }
        return keys.Distinct()
            .ToDictionary(key => key, key => new ActivityKnowledge(key.Type, key.Id, titles.GetValueOrDefault(key),
                new(key.WorkspaceId, tree.Topology.Paths.GetValueOrDefault(key.WorkspaceId), workspaceById.GetValueOrDefault(key.WorkspaceId)?.Name)));
    }

    private async Task<ActivityCoverageEvidence> ReadCoverageAsync(ActivityWindow window, IQueryable<long> observed,
        CancellationToken cancellationToken)
    {
        if (window.From >= window.ObservedTo) return new(null, [], null, null);
        var transitions = db.ApplicationSettings.AsNoTracking()
            .Where(row => row.Key.StartsWith(ActivityCollectionSetting.TransitionKeyPrefix));
        var end = ExclusiveDatabaseEnd(window);
        // Keys share a prefix and carry a fixed-width D19 ordinal; UUID order need not match commit order.
        var prior = await transitions.Where(row => row.UpdatedAt < window.From)
            .OrderByDescending(row => row.UpdatedAt).ThenByDescending(row => EF.Functions.Collate(row.Key, "C")).FirstOrDefaultAsync(cancellationToken);
        var boundaries = await transitions.Where(row => row.UpdatedAt >= window.From && row.UpdatedAt < end)
            .OrderBy(row => row.UpdatedAt).ThenBy(row => EF.Functions.Collate(row.Key, "C")).ToArrayAsync(cancellationToken);
        var first = await observed.Order().Select(at => (long?)at).FirstOrDefaultAsync(cancellationToken);
        var last = first is null ? null : await observed.OrderDescending().Select(at => (long?)at).FirstOrDefaultAsync(cancellationToken);
        return new(prior is null ? null : ToBoundary(prior), boundaries.Select(ToBoundary).ToArray(),
            first is { } firstNano ? UnixNanoTime.ToUtc(firstNano) : null, last is { } lastNano ? UnixNanoTime.ToUtc(lastNano) : null);
    }

    private async Task<ActivityWindow> ResolveWindowAsync(ActivityDateRange dates, CancellationToken cancellationToken)
    {
        // The first read acquires the repeatable-read snapshot; BEGIN alone does not.
        await db.ApplicationSettings.AnyAsync(row => row.Key == ActivityCollectionSetting.Key, cancellationToken);
        return dates.Resolve(timeProvider.GetUtcNow());
    }

    private static DateTimeOffset ExclusiveDatabaseEnd(ActivityWindow window)
    {
        var end = window.ObservedTo.ToUniversalTime();
        // Persisted timestamps have microsecond precision; round an exclusive bound up, not down.
        var remainder = end.Ticks % TimeSpan.TicksPerMicrosecond;
        return remainder == 0 ? end : end.AddTicks(TimeSpan.TicksPerMicrosecond - remainder);
    }

    private Task<T> InSnapshotAsync<T>(Func<Task<T>> read, CancellationToken cancellationToken) =>
        ActivityDatabaseFailure.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
            var result = await read();
            await transaction.CommitAsync(cancellationToken);
            return result;
        }, cancellationToken);

    private static ActivityCollectionBoundary ToBoundary(ApplicationSetting setting) =>
        new(bool.Parse(setting.ValueJson), setting.UpdatedAt);

    private static long DurationMs(ActivitySpanRead call) => (call.EndTimeUnixNano - call.StartTimeUnixNano) / 1_000_000;

    private static int Offset(PaginationQuery pagination) => (pagination.Page - 1) * pagination.PageSize;
    private static ActivityVersion ToVersion(string bucket) => bucket == ActivityCodes.UnknownVersion ? new(ActivityCodes.UnknownVersion, null) : new(ActivityCodes.KnownVersion, bucket);
}
