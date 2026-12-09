using ContextDepot.Domain.Telemetry;
using ContextDepot.Application.ActivityRecords.Dtos;
using ContextDepot.Application.Shared.Dtos;

namespace ContextDepot.Application.ActivityRecords.Contracts;

/// <summary>Provides read-only queries for agent calls and knowledge deliveries.</summary>
public interface IActivityQueryAppService
{
    /// <summary>Returns the current UTC day and the current day in the requested time zone, the collection setting and registered tool names.</summary>
    /// <param name="timeZone">The requested IANA time zone, or null for UTC.</param>
    /// <param name="cancellationToken">Cancels the availability lookup.</param>
    Task<ActivityAvailability> GetAvailabilityAsync(string? timeZone, CancellationToken cancellationToken);

    /// <summary>Validates date and call filters, then returns matching calls and date coverage.</summary>
    /// <param name="filters">The optional day range in the requested time zone (UTC when omitted), access key, agent source, tool name, outcome and returned knowledge scope.</param>
    /// <param name="pagination">The one-based page and page size.</param>
    /// <param name="cancellationToken">Cancels the asynchronous operation.</param>
    /// <returns>The matching call page and date coverage.</returns>
    Task<DatedActivityPage<AgentCallSummary>> ListCallsAsync(AgentCallFilters filters, PaginationQuery pagination,
        CancellationToken cancellationToken);

    /// <summary>Returns the historical call or reports that it does not exist.</summary>
    /// <param name="identity">The recorded native trace and span identifiers.</param>
    /// <param name="cancellationToken">Cancels the asynchronous operation.</param>
    /// <returns>The recorded call detail.</returns>
    Task<AgentCallDetail> GetCallAsync(SpanIdentity identity, CancellationToken cancellationToken);

    /// <summary>Returns the requested page of deliveries attached to a call, irrespective of workspace.</summary>
    /// <param name="identity">The recorded native trace and span identifiers.</param>
    /// <param name="pagination">The one-based page and page size.</param>
    /// <param name="cancellationToken">Cancels the asynchronous operation.</param>
    /// <returns>The requested delivery page.</returns>
    Task<ActivityPage<KnowledgeDelivery>> ListCallDeliveriesAsync(SpanIdentity identity, PaginationQuery pagination,
        CancellationToken cancellationToken);

    /// <summary>Returns a page of deliveries and date coverage for canonically identified knowledge.</summary>
    /// <param name="type">The knowledge type: context or document.</param>
    /// <param name="id">The knowledge identifier.</param>
    /// <param name="filters">The UTC day interval and optional document version.</param>
    /// <param name="pagination">The one-based page and page size.</param>
    /// <param name="cancellationToken">Cancels the asynchronous operation.</param>
    /// <returns>The matching delivery page and date coverage.</returns>
    Task<DatedActivityPage<KnowledgeDelivery>> ListKnowledgeDeliveriesAsync(string type, Guid id,
        KnowledgeActivityFilters filters, PaginationQuery pagination, CancellationToken cancellationToken);

    /// <summary>Returns the combined statistics, versions and first delivery page from a single read.</summary>
    /// <param name="type">The knowledge type: context or document.</param>
    /// <param name="id">The knowledge identifier.</param>
    /// <param name="filters">The UTC day interval and optional document version.</param>
    /// <param name="pageSize">The first-page size.</param>
    /// <param name="cancellationToken">Cancels the asynchronous operation.</param>
    /// <returns>The combined usage statistics, version options and first delivery page.</returns>
    Task<KnowledgeUsageStatistics> GetKnowledgeStatisticsAsync(string type, Guid id,
        KnowledgeActivityFilters filters, int pageSize, CancellationToken cancellationToken);
}
