using ContextDepot.Application.ActivityRecords;
using ContextDepot.Application.ActivityRecords.Dtos;
using ContextDepot.Application.Documents.Contracts;
using ContextDepot.Application.Documents.Dtos;
using ContextDepot.Application.Settings.Dtos;
using ContextDepot.Application.Shared.Dtos;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Domain.ActivityRecords;
using ContextDepot.Domain.Documents;
using ContextDepot.Domain.Telemetry;
using ContextDepot.Domain.Workspaces;
using ContextDepot.Infrastructure.Exceptions;
using ContextDepot.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace ContextDepot.Infrastructure.Tests;

public sealed class ActivityTelemetryRepositoryTests
{
    [PostgreSqlFact]
    public async Task NativeHistoryAndDailyCountsAreAtomicIdempotentAndScoped()
    {
        await using var fixture = await SetupDatabaseFixture.CreateAsync();
        await using var db = fixture.CreateDb(unrestricted: true);
        var now = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero).AddTicks(5);
        var start = now.AddDays(-1).Date.AddTicks(-100);
        var day = DateOnly.FromDateTime(now.UtcDateTime);
        var workspace = new Workspace(Guid.CreateVersion7(), null, "Team", "team", null, now.AddDays(-3));
        var document = new Document(Guid.CreateVersion7(), workspace.Id, "guide.md", "Guide", now.AddDays(-3));
        db.AddRange(workspace, document);
        await db.SaveChangesAsync();
        var repo = new ActivityRecordRepository(db, new GuidV7IdGenerator());
        var writer = new ActivityRecordWriter(repo);
        var identity = SpanIdentity.Create(default);
        var call = new ActivityCall(identity, null, Guid.CreateVersion7(), null, "context_search",
            new DateTimeOffset(start, TimeSpan.Zero), TimeSpan.FromTicks(30), ActivityOutcome.Succeeded, null);
        var hash = new string('b', 64);
        ActivityDeliveryReference[] references =
        [
            new(workspace.Id, document.Id, KnowledgePresentation.Excerpt, hash),
            new(workspace.Id, document.Id, KnowledgePresentation.Excerpt)
        ];
        // Completion crossed midnight even though the monotonic span end did not.
        var servedAt = new DateTimeOffset(start.Date.AddDays(1), TimeSpan.Zero).AddTicks(2);
        await using var otherDb = fixture.CreateDb();
        var otherWriter = new ActivityRecordWriter(new ActivityRecordRepository(otherDb, new GuidV7IdGenerator()));
        var attempts = await Task.WhenAll(writer.WriteAsync(call, references, servedAt, default),
            otherWriter.WriteAsync(call, references.Reverse().ToArray(), servedAt, default));
        Assert.Single(attempts, added => added);
        var conflict = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            writer.WriteAsync(call with { AgentSource = "pi" }, references, servedAt, default));
        Assert.Equal(InfrastructureErrorCodes.OtlpSpanIdentityConflict, conflict.Message);
        Assert.Single(await db.Spans.AsNoTracking().ToArrayAsync());
        Assert.Single(await db.SpanEvents.AsNoTracking().ToArrayAsync());
        Assert.Equal(3, await db.KnowledgeDaily.CountAsync());
        Assert.All(await db.KnowledgeDaily.AsNoTracking().ToArrayAsync(), row =>
        {
            Assert.Equal(1, row.ServedCount);
            Assert.Equal(7, row.Id.Version);
            Assert.Equal(DateOnly.FromDateTime(servedAt.UtcDateTime), row.UtcDay);
            Assert.Equal(UnixNanoTime.FromUtc(servedAt), row.LastServedAtUnixNano);
        });

        var foreign = SpanIdentity.Create(default);
        db.Spans.Add(new()
        {
            TraceId = foreign.TraceId, SpanId = foreign.SpanId, Name = ActivityTelemetry.CallName,
            InstrumentationScope = "{\"name\":\"OtherScope\"}", Resource = "{}", Kind = 1, Attributes = "[]",
            StartTimeUnixNano = UnixNanoTime.FromUtc(servedAt), EndTimeUnixNano = UnixNanoTime.FromUtc(servedAt), Events = []
        });
        db.SpanEvents.Add(new()
        {
            TraceId = foreign.TraceId, SpanId = foreign.SpanId, EventIndex = 0, Name = ActivityTelemetry.ReturnedName,
            TimeUnixNano = UnixNanoTime.FromUtc(servedAt), Attributes = "[]"
        });
        await db.SaveChangesAsync();
        await repo.RebuildDayAsync(DateOnly.FromDateTime(servedAt.UtcDateTime), default);
        Assert.Equal(3, await db.KnowledgeDaily.CountAsync());

        // A same-day observation at asOf itself must not leak out of the daily rollup.
        Assert.True(await writer.WriteAsync(call with { Identity = SpanIdentity.Create(default), StartedAt = now.AddTicks(-2) },
            references, now, default));
        Assert.True(await writer.WriteAsync(call with { Identity = SpanIdentity.Create(default), StartedAt = now.AddTicks(-1) },
            [references[0]], now.AddTicks(-1), default));
        var query = new ActivityQueryRepository(db, new VisibleWorkspaceTopologyProvider(db), new ExistingMarkdown(), new FixedClock(now));
        var dates = new ActivityDateRange(day.AddDays(-3), day.AddDays(1));
        var list = await query.ListCallsAsync(new(dates, new PaginationQuery(), null, null, null, null), default);
        Assert.Equal(3, list.Page.TotalCount);
        Assert.Null(await query.FindCallAsync(foreign, default));
        var detail = Assert.IsType<AgentCallDetail>(await query.FindCallAsync(identity, default));
        Assert.Equal(SpanIdentity.Format(identity.TraceId), detail.TraceId);
        Assert.Equal(SpanIdentity.Format(identity.SpanId), detail.SpanId);
        Assert.Null(detail.AccessKey.Label);
        var callDeliveries = await query.ListCallDeliveriesAsync(identity, new PaginationQuery(), default);
        var evt = Assert.Single(Assert.IsType<ActivityPage<KnowledgeDelivery>>(callDeliveries).Items);
        Assert.Equal((detail.TraceId, detail.SpanId, 0, servedAt), (evt.TraceId, evt.SpanId, evt.EventIndex, evt.ServedAt));
        var documentRead = Assert.IsType<ActivityKnowledgeRead>(await query.ReadKnowledgeAsync(
            new(ActivityContentKind.Document, document.Id, dates, hash, new PaginationQuery()), true, default));
        Assert.Equal(2, documentRead.Deliveries.TotalCount);
        Assert.Equal(2, Assert.Single(documentRead.Totals).Count);
        Assert.Equal([hash, null], documentRead.AvailableVersions.Select(version => version.ContentHash));

        var scope = new AgentCallKnowledgeScope(ActivityContentKind.Document, document.Id, hash);
        var timeline = new AgentCallQuery(dates, new PaginationQuery { Page = 2, PageSize = 1 }, null, null, null, null, scope);
        var secondPage = await query.ListCallsAsync(timeline, default);
        Assert.Equal(2, secondPage.Page.TotalCount); // The event exactly at asOf was excluded before counting and paging.
        Assert.Equal(detail.SpanId, Assert.Single(secondPage.Page.Items).SpanId); // Sorted by call start.
        var startDay = DateOnly.FromDateTime(start);
        var startDates = new ActivityDateRange(startDay, startDay.AddDays(1));
        var crossMidnight = await query.ListCallsAsync(timeline with { Dates = startDates, Pagination = new() }, default);
        Assert.Equal(detail.SpanId, Assert.Single(crossMidnight.Page.Items).SpanId);
        Assert.Equal((detail.StartedAt, detail.StartedAt), (crossMidnight.Evidence.FirstObserved, crossMidnight.Evidence.LastObserved));
        var startDayStatistics = Assert.IsType<ActivityKnowledgeRead>(await query.ReadKnowledgeAsync(
            new(ActivityContentKind.Document, document.Id, startDates, hash, new PaginationQuery()), true, default));
        Assert.Empty(startDayStatistics.Totals); // The return belongs to the following UTC day in statistics.
        Assert.Equal(0, startDayStatistics.Deliveries.TotalCount);
    }

    [PostgreSqlFact]
    public async Task KnowledgeCoverageUsesOnlyTheRequestedWorkspaceKindAndKnowledgeBeforeVersionFiltering()
    {
        await using var fixture = await SetupDatabaseFixture.CreateAsync();
        await using var db = fixture.CreateDb(unrestricted: true);
        var now = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        var workspace = new Workspace(Guid.CreateVersion7(), null, "Team", "team", null, now);
        var otherWorkspace = new Workspace(Guid.CreateVersion7(), null, "Other", "other", null, now);
        var document = new Document(Guid.CreateVersion7(), workspace.Id, "guide.md", "Guide", now);
        var unread = new Document(Guid.CreateVersion7(), workspace.Id, "unread.md", "Unread", now);
        db.AddRange(workspace, otherWorkspace, document, unread);
        await db.SaveChangesAsync();

        var writer = new ActivityRecordWriter(new ActivityRecordRepository(db, new GuidV7IdGenerator()));
        var first = now.AddHours(-3);
        var last = now.AddHours(-2);
        var hash = new string('a', 64);
        var selected = new ActivityDeliveryReference(workspace.Id, document.Id, KnowledgePresentation.Excerpt, hash);
        // Historical references need not resolve to current entities. Keep one identity component
        // different at a time to catch missing knowledge, workspace or kind predicates.
        await RecordAsync(first.AddMinutes(-1), selected with { KnowledgeId = Guid.CreateVersion7() });
        await RecordAsync(first, selected);
        await RecordAsync(last, selected with { ContentHash = null });
        await RecordAsync(last.AddMinutes(1), selected with { WorkspaceId = otherWorkspace.Id });
        await RecordAsync(last.AddMinutes(2), new(workspace.Id, document.Id, KnowledgePresentation.ContextResult));

        var repository = new ActivityQueryRepository(db, new VisibleWorkspaceTopologyProvider(db), new ExistingMarkdown(), new FixedClock(now));
        var day = DateOnly.FromDateTime(now.UtcDateTime);
        var query = new KnowledgeActivityQuery(ActivityContentKind.Document, document.Id, new(day, day.AddDays(1)),
            ActivityCodes.AllVersions, new PaginationQuery());
        var allVersions = Assert.IsType<ActivityKnowledgeRead>(await repository.ReadKnowledgeAsync(query, true, default));
        Assert.Equal((first, last), (allVersions.Evidence.FirstObserved, allVersions.Evidence.LastObserved));
        Assert.Equal(2, allVersions.Deliveries.TotalCount);
        var oneVersion = Assert.IsType<ActivityKnowledgeRead>(await repository.ReadKnowledgeAsync(query with { Version = hash }, true, default));
        Assert.Equal(first, Assert.Single(oneVersion.Deliveries.Items).ServedAt);
        Assert.Equal((first, last), (oneVersion.Evidence.FirstObserved, oneVersion.Evidence.LastObserved));
        var noHistory = Assert.IsType<ActivityKnowledgeRead>(await repository.ReadKnowledgeAsync(query with { Id = unread.Id }, false, default));
        Assert.Empty(noHistory.Deliveries.Items);
        Assert.Null(noHistory.Evidence.FirstObserved);
        Assert.Null(noHistory.Evidence.LastObserved);

        var scope = new AgentCallKnowledgeScope(ActivityContentKind.Document, document.Id, ActivityCodes.AllVersions);
        var timeline = new AgentCallQuery(query.Dates, new PaginationQuery(), null, null, null, null, scope);
        var allCalls = await repository.ListCallsAsync(timeline, default);
        Assert.Equal(2, allCalls.Page.TotalCount);
        Assert.Equal([last, first], allCalls.Page.Items.Select(call => call.StartedAt));
        var unknownCalls = await repository.ListCallsAsync(timeline with { Knowledge = scope with { Version = ActivityCodes.UnknownVersion } }, default);
        Assert.Equal(last, Assert.Single(unknownCalls.Page.Items).StartedAt);
        var noMatchingTool = await repository.ListCallsAsync(timeline with { ToolName = "context_get", Knowledge = scope with { Version = hash } }, default);
        Assert.Empty(noMatchingTool.Page.Items);
        Assert.Equal((first, last), (noMatchingTool.Evidence.FirstObserved, noMatchingTool.Evidence.LastObserved));

        await using var restrictedDb = fixture.CreateDb();
        var restricted = new ActivityQueryRepository(restrictedDb, new VisibleWorkspaceTopologyProvider(restrictedDb), new ExistingMarkdown(), new FixedClock(now));
        var denied = await Assert.ThrowsAsync<ContextDepotApplicationException>(() => restricted.ListCallsAsync(timeline, default));
        Assert.Equal(ApplicationErrorCodes.DocumentNotFound, denied.ErrorCode);

        async Task RecordAsync(DateTimeOffset at, ActivityDeliveryReference reference)
        {
            var call = new ActivityCall(SpanIdentity.Create(default), null, Guid.CreateVersion7(), null, "context_search",
                at, TimeSpan.Zero, ActivityOutcome.Succeeded, null);
            Assert.True(await writer.WriteAsync(call, [reference], at, default));
        }
    }

    [PostgreSqlFact]
    public async Task ProjectionFailureRollsBackBothFactsAndAllowsRetryWithTheSameIdentity()
    {
        await using var fixture = await SetupDatabaseFixture.CreateAsync();
        await using var db = fixture.CreateDb();
        var writer = new ActivityRecordWriter(new ActivityRecordRepository(db, new GuidV7IdGenerator()));
        var now = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        var call = new ActivityCall(SpanIdentity.Create(default), null, Guid.CreateVersion7(), null, "context_search",
            now, TimeSpan.Zero, ActivityOutcome.Succeeded, null);
        ActivityDeliveryReference[] references = [new(Guid.CreateVersion7(), Guid.CreateVersion7(), KnowledgePresentation.ContextResult)];
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE otel.knowledge_daily ADD CONSTRAINT activity_test_projection_failure CHECK (false)");
        await Assert.ThrowsAsync<DbUpdateException>(() => writer.WriteAsync(call, references, now, default));
        Assert.Empty(await db.Spans.AsNoTracking().ToArrayAsync());
        Assert.Empty(await db.SpanEvents.AsNoTracking().ToArrayAsync());
        Assert.Empty(await db.KnowledgeDaily.AsNoTracking().ToArrayAsync());
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE otel.knowledge_daily DROP CONSTRAINT activity_test_projection_failure");
        Assert.True(await writer.WriteAsync(call, references, now, default));
        Assert.False(await writer.WriteAsync(call, references, now, default));
        Assert.Single(await db.KnowledgeDaily.AsNoTracking().ToArrayAsync());
    }

    [PostgreSqlFact]
    public async Task DisclosureToggleDoesNotChangeCollectionCoverageHistory()
    {
        await using var fixture = await SetupDatabaseFixture.CreateAsync();
        await using var db = fixture.CreateDb();
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        var repo = new ActivityCollectionSettingsRepository(db, clock, new GuidV7IdGenerator());
        Assert.Equal(new ActivityCollectionSettings(false, false, null), await repo.GetAsync(default));
        var enabled = await repo.SaveAsync(new() { IncludeKnowledgeDetails = true }, default);
        Assert.Equal(new ActivityCollectionSettings(false, true, null), enabled.Settings);
        var collectionTime = clock.GetUtcNow();
        var collecting = await repo.SaveAsync(new() { CollectionEnabled = true }, default);
        Assert.Equal(new ActivityCollectionSettings(true, true, collectionTime), collecting.Settings);
        Assert.Equal(enabled.DisclosureRevision, collecting.DisclosureRevision);
        // Disclosure revisions must still change when toggling within the same clock tick.
        var narrowed = await repo.SaveAsync(new() { IncludeKnowledgeDetails = false }, default);
        Assert.Equal(new ActivityCollectionSettings(true, false, collectionTime), narrowed.Settings);
        Assert.True(narrowed.DisclosureRevision > collecting.DisclosureRevision);
        Assert.Equal(1, await db.ApplicationSettings.CountAsync(row => row.Key.StartsWith("ActivityRecords:CollectionTransition:")));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class ExistingMarkdown : IMarkdownStore
    {
        public Task<bool> ExistsAsync(string relativePath, CancellationToken cancellationToken) => Task.FromResult(true);
        public Task<MarkdownDocument?> GetAsync(string relativePath, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task WriteAtomicAsync(string relativePath, string content, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task DeleteAsync(string relativePath, CancellationToken cancellationToken) => throw new NotSupportedException();
        public bool CanReadAndWrite() => true;
    }
}
