using ContextDepot.Application.ActivityRecords;
using ContextDepot.Application.ActivityRecords.Contracts;
using ContextDepot.Application.ActivityRecords.Dtos;
using ContextDepot.Application.Settings.Contracts;
using ContextDepot.Application.Settings.Dtos;
using ContextDepot.Application.Shared.Dtos;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Domain.ActivityRecords;
using Moq;

namespace ContextDepot.Application.Tests.ActivityRecords;

public sealed class ActivityQueryAppServiceTests
{
    [Fact]
    public async Task ListCallsAsync_UsesNewUtcDayAndReportsAnEnabledWindowAsUnknown()
    {
        var now = new DateTimeOffset(2026, 11, 30, 0, 0, 1, TimeSpan.Zero);
        var clock = new Mock<TimeProvider>(MockBehavior.Strict);
        var repository = new Mock<IActivityQueryRepository>(MockBehavior.Strict);
        var firstEnabled = now.AddHours(-1);
        repository.Setup(value => value.ListCallsAsync(It.Is<AgentCallQuery>(query =>
                query.Dates.FromDay == null && query.Dates.ToDay == null &&
                query.AgentSource == "codex" && query.Outcome == ActivityOutcome.Failed), CancellationToken.None))
            .Returns((AgentCallQuery query, CancellationToken _) =>
            {
                var window = query.Dates.Resolve(now);
                Assert.Equal(new DateOnly(2026, 11, 24), window.FromDay);
                Assert.Equal(new DateOnly(2026, 12, 1), window.ToDay);
                return Task.FromResult((new ActivityPage<AgentCallSummary>([], 0, 1, 12), window,
                    new ActivityCoverageEvidence(null, [new(true, firstEnabled)], null, null)));
            });
        var service = new ActivityQueryAppService(repository.Object, Mock.Of<IActivityCollectionSettingsService>(),
            Mock.Of<IActivityToolCatalog>(), clock.Object);

        var response = await service.ListCallsAsync(
            new AgentCallFilters { AgentSource = "Codex", Outcome = "failed" }, new(), CancellationToken.None);

        Assert.Equal(now, response.AsOf);
        Assert.Equal("unknown", response.Coverage.Status);
        Assert.Equal(firstEnabled, response.Coverage.EffectiveFrom);
        Assert.Equal(now, response.Coverage.EffectiveTo);
        Assert.Equal(new[] { "beforeCollection", "coverageUnknown" }, response.Coverage.Reasons);
    }

    [Theory]
    [InlineData("Asia/Shanghai", 30)]
    [InlineData("America/Los_Angeles", 29)]
    [InlineData(null, 30)]
    public async Task Availability_ReturnsTheLocalAndUtcDayFromTheSameInstant(string? timeZone, int localDay)
    {
        var now = new DateTimeOffset(2026, 11, 30, 0, 0, 1, TimeSpan.Zero);
        var clock = new Mock<TimeProvider>();
        clock.Setup(value => value.GetUtcNow()).Returns(now);
        var settings = new Mock<IActivityCollectionSettingsService>();
        settings.Setup(value => value.GetAsync(CancellationToken.None)).ReturnsAsync(new ActivityCollectionSettings(true, false, null));
        var tools = new Mock<IActivityToolCatalog>();
        tools.Setup(value => value.GetToolNames()).Returns(["context_search"]);
        var service = new ActivityQueryAppService(Mock.Of<IActivityQueryRepository>(), settings.Object, tools.Object, clock.Object);

        var result = await service.GetAvailabilityAsync(timeZone, CancellationToken.None);

        Assert.Equal(new DateOnly(2026, 11, 30), result.CurrentDayUtc);
        Assert.Equal(new DateOnly(2026, 11, localDay), result.CurrentDay);
    }

    [Theory]
    [InlineData(3, 8, 23, 8, 7)]
    [InlineData(11, 1, 25, 7, 8)]
    public async Task ListCallsAsync_ConvertsEachMidnightSeparatelyAcrossDst(int month, int day, int hours, int fromHour, int toHour)
    {
        var from = new DateOnly(2026, month, day);
        var to = from.AddDays(1);
        var expectedFrom = new DateTimeOffset(from.ToDateTime(new TimeOnly(fromHour, 0)), TimeSpan.Zero);
        var expectedTo = new DateTimeOffset(to.ToDateTime(new TimeOnly(toHour, 0)), TimeSpan.Zero);
        var now = expectedTo.AddDays(1);
        var repository = new Mock<IActivityQueryRepository>(MockBehavior.Strict);
        repository.Setup(value => value.ListCallsAsync(It.IsAny<AgentCallQuery>(), CancellationToken.None))
            .Returns((AgentCallQuery query, CancellationToken _) =>
            {
                var window = query.Dates.Resolve(now);
                Assert.Equal(expectedFrom, window.From);
                Assert.Equal(expectedTo, window.ObservedTo);
                Assert.Equal(TimeSpan.FromHours(hours), window.To - window.From);
                return Task.FromResult((new ActivityPage<AgentCallSummary>([], 0, 1, 12), window,
                    new ActivityCoverageEvidence(null, [], null, null)));
            });
        var service = new ActivityQueryAppService(repository.Object, Mock.Of<IActivityCollectionSettingsService>(),
            Mock.Of<IActivityToolCatalog>(), TimeProvider.System);

        await service.ListCallsAsync(new()
        {
            FromDay = from.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            ToDay = to.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            TimeZone = "America/Los_Angeles"
        }, new(), CancellationToken.None);
        repository.VerifyAll();
    }

    [Fact]
    public async Task ListCallsAsync_KeepsEarlyBeijingMorningsOnTheirOwnLocalDay()
    {
        // 2026-12-09 00:00 in Asia/Shanghai is 2026-12-08 16:00 UTC: the first eight local hours of the day fall on the previous UTC date.
        var expectedFrom = new DateTimeOffset(2026, 12, 8, 16, 0, 0, TimeSpan.Zero);
        var expectedTo = new DateTimeOffset(2026, 12, 9, 16, 0, 0, TimeSpan.Zero);
        var now = expectedTo.AddDays(1);
        var repository = new Mock<IActivityQueryRepository>(MockBehavior.Strict);
        repository.Setup(value => value.ListCallsAsync(It.IsAny<AgentCallQuery>(), CancellationToken.None))
            .Returns((AgentCallQuery query, CancellationToken _) =>
            {
                var window = query.Dates.Resolve(now);
                Assert.Equal(expectedFrom, window.From);
                Assert.Equal(expectedTo, window.ObservedTo);
                return Task.FromResult((new ActivityPage<AgentCallSummary>([], 0, 1, 12), window,
                    new ActivityCoverageEvidence(null, [], null, null)));
            });
        var service = new ActivityQueryAppService(repository.Object, Mock.Of<IActivityCollectionSettingsService>(),
            Mock.Of<IActivityToolCatalog>(), TimeProvider.System);

        await service.ListCallsAsync(new()
        {
            FromDay = "2026-12-09",
            ToDay = "2026-12-10",
            TimeZone = "Asia/Shanghai"
        }, new(), CancellationToken.None);
        repository.VerifyAll();
    }

    [Theory]
    [InlineData("Mars/Olympus")]
    [InlineData("../Asia/Shanghai")]
    public async Task ListCallsAsync_RejectsUnknownTimeZonesBeforeReading(string timeZone)
    {
        var repository = new Mock<IActivityQueryRepository>(MockBehavior.Strict);
        var service = new ActivityQueryAppService(repository.Object, Mock.Of<IActivityCollectionSettingsService>(),
            Mock.Of<IActivityToolCatalog>(), TimeProvider.System);

        var error = await Assert.ThrowsAsync<ContextDepotApplicationException>(() =>
            service.ListCallsAsync(new() { TimeZone = timeZone }, new(), CancellationToken.None));

        Assert.Equal(ApplicationErrorCodes.InvalidResourceQuery, error.ErrorCode);
        Assert.Contains("timeZone", error.FieldErrorCodes!.Keys);
        repository.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("Failed")]
    [InlineData("1")]
    [InlineData("failed,")]
    public async Task ListCallsAsync_RejectsNonWireOutcomeBeforeAnyRead(string outcome)
    {
        var repository = new Mock<IActivityQueryRepository>(MockBehavior.Strict);
        var service = new ActivityQueryAppService(repository.Object, Mock.Of<IActivityCollectionSettingsService>(),
            Mock.Of<IActivityToolCatalog>(), TimeProvider.System);

        var result = await Assert.ThrowsAsync<ContextDepotApplicationException>(() => service.ListCallsAsync(
            new AgentCallFilters { Outcome = outcome }, new PaginationQuery(), CancellationToken.None));

        Assert.Equal(ApplicationErrorCodes.InvalidResourceQuery, result.ErrorCode);
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ListCallsAsync_RejectsAnInvalidRangeBeforeAnyRead()
    {
        var repository = new Mock<IActivityQueryRepository>(MockBehavior.Strict);
        var service = new ActivityQueryAppService(repository.Object, Mock.Of<IActivityCollectionSettingsService>(),
            Mock.Of<IActivityToolCatalog>(), TimeProvider.System);

        var result = await Assert.ThrowsAsync<ContextDepotApplicationException>(() => service.ListCallsAsync(
            new AgentCallFilters { FromDay = "2024-01-01", ToDay = "2024-04-02" }, new PaginationQuery(), CancellationToken.None));
        Assert.Equal(ApplicationErrorCodes.InvalidResourceQuery, result.ErrorCode);
        repository.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(null, false, "all", "version")]
    [InlineData("document", false, null, "knowledgeId")]
    [InlineData(null, true, null, "knowledgeType")]
    [InlineData("Document", true, null, "knowledgeType")]
    [InlineData("context", true, "unknown", "version")]
    [InlineData("document", true, "", "version")]
    [InlineData("document", true, "invalid-hash", "version")]
    public async Task ListCallsAsync_RejectsInvalidKnowledgeScopeBeforeAnyRead(string? type, bool withId, string? version, string field)
    {
        var repository = new Mock<IActivityQueryRepository>(MockBehavior.Strict);
        var service = new ActivityQueryAppService(repository.Object, Mock.Of<IActivityCollectionSettingsService>(),
            Mock.Of<IActivityToolCatalog>(), TimeProvider.System);

        var error = await Assert.ThrowsAsync<ContextDepotApplicationException>(() => service.ListCallsAsync(new()
        {
            KnowledgeType = type, KnowledgeId = withId ? Guid.CreateVersion7() : null, Version = version
        }, new(), CancellationToken.None));

        Assert.Equal(ApplicationErrorCodes.InvalidResourceQuery, error.ErrorCode);
        Assert.Contains(field, error.FieldErrorCodes!.Keys);
        repository.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("context", null, "all")]
    [InlineData("document", "unknown", "unknown")]
    [InlineData("document", "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA",
        "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task ListCallsAsync_NormalizesKnowledgeScope(string type, string? version, string expectedVersion)
    {
        var id = Guid.CreateVersion7();
        var repository = new Mock<IActivityQueryRepository>(MockBehavior.Strict);
        var window = new ActivityDateRange(null, null).Resolve(TimeProvider.System.GetUtcNow());
        var expected = new AgentCallKnowledgeScope(ActivityCodes.Parse<ActivityContentKind>(type)!.Value, id, expectedVersion);
        repository.Setup(value => value.ListCallsAsync(It.Is<AgentCallQuery>(query => query.Knowledge == expected), CancellationToken.None))
            .ReturnsAsync((new ActivityPage<AgentCallSummary>([], 0, 1, 12), window, new ActivityCoverageEvidence(null, [], null, null)));
        var service = new ActivityQueryAppService(repository.Object, Mock.Of<IActivityCollectionSettingsService>(),
            Mock.Of<IActivityToolCatalog>(), TimeProvider.System);

        await service.ListCallsAsync(new() { KnowledgeType = type, KnowledgeId = id, Version = version }, new(), CancellationToken.None);

        repository.VerifyAll();
    }

    [Fact]
    public void ExplicitTomorrow_IsValidatedAgainstTheSnapshotClockAcrossUtcMidnight()
    {
        var dates = new ActivityDateRange(new DateOnly(2026, 11, 29), new DateOnly(2026, 12, 1));
        var midnight = new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);
        var error = Assert.Throws<ContextDepotApplicationException>(() => dates.Resolve(midnight.AddTicks(-1)));
        Assert.Equal(ApplicationErrorCodes.InvalidResourceQuery, error.ErrorCode);

        var window = dates.Resolve(midnight);
        Assert.Equal(midnight, window.AsOf);
        Assert.Equal(midnight, window.ObservedTo);
        Assert.Equal(new DateOnly(2026, 12, 1), window.ToDay);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task KnowledgeSubresources_TranslateAbsentCanonicalDocumentToDocumentNotFound(bool includeStatistics)
    {
        var id = Guid.CreateVersion7();
        using var cancellation = new CancellationTokenSource();
        var repository = new Mock<IActivityQueryRepository>(MockBehavior.Strict);
        repository.Setup(value => value.ReadKnowledgeAsync(It.Is<KnowledgeActivityQuery>(query =>
                query.Id == id && query.Type == ActivityContentKind.Document), includeStatistics, cancellation.Token))
            .ReturnsAsync((ActivityKnowledgeRead?)null);
        var service = new ActivityQueryAppService(repository.Object, Mock.Of<IActivityCollectionSettingsService>(),
            Mock.Of<IActivityToolCatalog>(), Mock.Of<TimeProvider>(MockBehavior.Strict));

        var error = await Assert.ThrowsAsync<ContextDepotApplicationException>(() => includeStatistics
            ? service.GetKnowledgeStatisticsAsync("document", id, new KnowledgeActivityFilters(), 12, cancellation.Token)
            : (Task)service.ListKnowledgeDeliveriesAsync("document", id, new KnowledgeActivityFilters(), new PaginationQuery(), cancellation.Token));

        Assert.Equal(ApplicationErrorCodes.DocumentNotFound, error.ErrorCode);
    }

    [Fact]
    public async Task GetKnowledgeStatisticsAsync_OrdersPresentationsByEnumOrdinal()
    {
        var id = Guid.CreateVersion7();
        var workspaceId = Guid.CreateVersion7();
        var now = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
        var window = new ActivityDateRange(null, null).Resolve(now);
        var knowledge = new ActivityKnowledge("context", id, "Database", new(workspaceId, "ops", "Ops"));
        var totals = new[]
        {
            new ActivityDeliveryTotal("context_get", "contextDetail", 1, now.AddMinutes(-1)),
            new ActivityDeliveryTotal("context_search", "contextResult", 2, now)
        };
        var read = new ActivityKnowledgeRead(
            knowledge,
            new ActivityPage<KnowledgeDelivery>([], 3, 1, 12),
            window,
            new ActivityCoverageEvidence(new(true, window.From.AddHours(-1)), [], now.AddMinutes(-1), now),
            totals,
            []);
        var repository = new Mock<IActivityQueryRepository>(MockBehavior.Strict);
        repository.Setup(value => value.ReadKnowledgeAsync(It.Is<KnowledgeActivityQuery>(query =>
                query.Id == id && query.Type == ActivityContentKind.Context), true, CancellationToken.None))
            .ReturnsAsync(read);
        var service = new ActivityQueryAppService(repository.Object, Mock.Of<IActivityCollectionSettingsService>(),
            Mock.Of<IActivityToolCatalog>(), Mock.Of<TimeProvider>(MockBehavior.Strict));

        var statistics = await service.GetKnowledgeStatisticsAsync(
            "context", id, new KnowledgeActivityFilters(), 12, CancellationToken.None);

        Assert.Equal(["contextResult", "contextDetail"],
            statistics.ByPresentation.Select(item => item.Presentation).ToArray());
        Assert.Equal(["context_get", "context_search"],
            statistics.ByTool.Select(item => item.ToolName).ToArray());
    }
}
