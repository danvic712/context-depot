using ContextDepot.Domain.Telemetry;
using ContextDepot.Domain.ActivityRecords;
using ContextDepot.Application.ActivityRecords.Contracts;
using ContextDepot.Application.ActivityRecords.Dtos;
using ContextDepot.Application.Settings.Contracts;
using System.Globalization;
using ContextDepot.Application.Shared.Dtos;
using ContextDepot.Application.Shared.Exceptions;

namespace ContextDepot.Application.ActivityRecords;

/// <summary>Validates and orchestrates read-only activity record requests.</summary>
public sealed class ActivityQueryAppService(IActivityQueryRepository repository, IActivityCollectionSettingsService settings,
    IActivityToolCatalog tools, TimeProvider timeProvider) : IActivityQueryAppService
{
    /// <inheritdoc />
    public async Task<ActivityAvailability> GetAvailabilityAsync(string? timeZone, CancellationToken cancellationToken)
    {
        var zone = ActivityCalendar.ResolveZone(timeZone);
        var setting = await settings.GetAsync(cancellationToken);
        var asOf = timeProvider.GetUtcNow();
        return new(setting.CollectionEnabled, DateOnly.FromDateTime(asOf.UtcDateTime),
            tools.GetToolNames().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(),
            ActivityCalendar.DayAt(asOf, zone));
    }

    /// <inheritdoc />
    public async Task<DatedActivityPage<AgentCallSummary>> ListCallsAsync(AgentCallFilters filters, PaginationQuery pagination,
        CancellationToken cancellationToken)
    {
        var dates = ParseDates(filters.FromDay, filters.ToDay) with { TimeZone = ActivityCalendar.ResolveZone(filters.TimeZone) };
        if (filters.AccessKeyId == Guid.Empty) throw Invalid("accessKeyId");
        if (filters.ToolName is not null && (string.IsNullOrWhiteSpace(filters.ToolName) || filters.ToolName.Any(char.IsControl)))
            throw Invalid("toolName");
        var parsedOutcome = ActivityCodes.Parse<ActivityOutcome>(filters.Outcome);
        if (filters.Outcome is not null && parsedOutcome is null) throw Invalid("outcome");
        var query = new AgentCallQuery(dates, CheckPagination(pagination), filters.AccessKeyId, NormalizeSource(filters.AgentSource), filters.ToolName,
            parsedOutcome, ParseCallKnowledgeScope(filters));
        var (page, window, evidence) = await repository.ListCallsAsync(query, cancellationToken);
        return WithCoverage(page, window, evidence);
    }

    /// <inheritdoc />
    public async Task<AgentCallDetail> GetCallAsync(SpanIdentity identity, CancellationToken cancellationToken) =>
        await repository.FindCallAsync(identity, cancellationToken)
        ?? throw new ContextDepotApplicationException(ApplicationErrorCodes.AgentCallNotFound);

    /// <inheritdoc />
    public async Task<ActivityPage<KnowledgeDelivery>> ListCallDeliveriesAsync(SpanIdentity identity, PaginationQuery pagination,
        CancellationToken cancellationToken) =>
        await repository.ListCallDeliveriesAsync(identity, CheckPagination(pagination), cancellationToken)
        ?? throw new ContextDepotApplicationException(ApplicationErrorCodes.AgentCallNotFound);

    /// <inheritdoc />
    public async Task<DatedActivityPage<KnowledgeDelivery>> ListKnowledgeDeliveriesAsync(string type, Guid id,
        KnowledgeActivityFilters filters, PaginationQuery pagination, CancellationToken cancellationToken)
    {
        var query = ParseKnowledgeQuery(type, id, filters, pagination);
        var result = await ReadKnowledgeAsync(query, false, cancellationToken);
        return WithCoverage(result.Deliveries, result.Window, result.Evidence);
    }

    /// <inheritdoc />
    public async Task<KnowledgeUsageStatistics> GetKnowledgeStatisticsAsync(string type, Guid id,
        KnowledgeActivityFilters filters, int pageSize, CancellationToken cancellationToken)
    {
        var query = ParseKnowledgeQuery(type, id, filters, new PaginationQuery { PageSize = pageSize });
        var result = await ReadKnowledgeAsync(query, true, cancellationToken);
        var coverage = ActivityCoveragePolicy.Evaluate(result.Window, result.Evidence);
        long? count = result.Totals.Count != 0 || coverage.Status == ActivityCodes.CoverageComplete ? result.Totals.Sum(total => total.Count) : null;
        return new(result.Window.AsOf, coverage, result.Knowledge, count, count is { } total ? Math.Max(total - 1, 0) : null,
            result.Totals.Count != 0 ? result.Totals.Max(row => row.LastServedAt) : null,
            result.Totals.GroupBy(row => row.ToolName, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => new ActivityToolCount(group.Key, group.Sum(row => row.Count))).ToArray(),
            result.Totals.GroupBy(row => row.Presentation, StringComparer.Ordinal)
                .OrderBy(group => (int?)ActivityCodes.Parse<KnowledgePresentation>(group.Key) ?? int.MaxValue)
                .ThenBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => new ActivityPresentationCount(group.Key, group.Sum(row => row.Count))).ToArray(),
            ActivityCodes.AdoptionNotObserved, result.AvailableVersions, result.Deliveries);
    }

    private async Task<ActivityKnowledgeRead> ReadKnowledgeAsync(KnowledgeActivityQuery query, bool includeStatistics,
        CancellationToken cancellationToken) =>
        await repository.ReadKnowledgeAsync(query, includeStatistics, cancellationToken)
        ?? throw new ContextDepotApplicationException(query.Type == ActivityContentKind.Context
            ? ApplicationErrorCodes.ContextNotFound : ApplicationErrorCodes.DocumentNotFound);

    private static KnowledgeActivityQuery ParseKnowledgeQuery(string type, Guid id, KnowledgeActivityFilters filters,
        PaginationQuery pagination)
    {
        var kind = ActivityCodes.Parse<ActivityContentKind>(type) ?? throw Invalid(nameof(type));
        var version = ParseVersion(kind, filters.Version);
        return new(kind, id, ParseDates(filters.FromDay, filters.ToDay), version, CheckPagination(pagination));
    }

    private static AgentCallKnowledgeScope? ParseCallKnowledgeScope(AgentCallFilters filters)
    {
        if (filters.KnowledgeType is null && filters.KnowledgeId is null)
        {
            if (filters.Version is not null) throw Invalid("version");
            return null;
        }

        var kind = ActivityCodes.Parse<ActivityContentKind>(filters.KnowledgeType) ?? throw Invalid("knowledgeType");
        if (filters.KnowledgeId is not { } id || id == Guid.Empty) throw Invalid("knowledgeId");
        return new(kind, id, ParseVersion(kind, filters.Version));
    }

    private static string ParseVersion(ActivityContentKind kind, string? version)
    {
        if (version is not (null or ActivityCodes.AllVersions) && (kind != ActivityContentKind.Document ||
                (version != ActivityCodes.UnknownVersion && !ActivityCodes.IsVersionHash(version))))
            throw Invalid("version");
        return version?.ToLowerInvariant() ?? ActivityCodes.AllVersions;
    }

    internal static ActivityDateRange ParseDates(string? fromDay, string? toDay)
    {
        if (fromDay is null && toDay is null) return new(null, null);
        if (!DateOnly.TryParseExact(fromDay, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from))
            throw Invalid("fromDay");
        if (!DateOnly.TryParseExact(toDay, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var to) ||
            to <= from || to.DayNumber - from.DayNumber > 90)
            throw Invalid("toDay");
        return new(from, to);
    }

    private static string? NormalizeSource(string? source)
    {
        if (source is null) return null;
        if (source.AsSpan().Trim(" \t").Equals(ActivityCodes.UnknownSource, StringComparison.OrdinalIgnoreCase)) return ActivityCodes.UnknownSource;
        return ActivityAgentSource.Normalize(source) ?? throw Invalid("agentSource");
    }

    private static PaginationQuery CheckPagination(PaginationQuery pagination)
    {
        if (!pagination.IsValid())
            throw Invalid(pagination.Page is < 1 or > PaginationQuery.MaximumPage ? "page" : "pageSize");
        return pagination;
    }

    private static ContextDepotApplicationException Invalid(string field) => ActivityDateRange.Invalid(field);

    private static DatedActivityPage<T> WithCoverage<T>(ActivityPage<T> page, ActivityWindow window, ActivityCoverageEvidence evidence) =>
        new(page.Items, page.TotalCount, page.Page, page.PageSize, window.AsOf, ActivityCoveragePolicy.Evaluate(window, evidence));
}
