using ContextDepot.Application.ActivityRecords.Contracts;
using ContextDepot.Application.ActivityRecords.Dtos;
using ContextDepot.Application.Shared.Dtos;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Domain.Telemetry;
using Microsoft.AspNetCore.Mvc;

namespace ContextDepot.Controllers;

/// <summary>Exposes historical, authenticated MCP invocations and the knowledge they returned.</summary>
/// <param name="activity">The activity query application service.</param>
[ApiController]
[Route("api/agent-calls")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AgentCallsController(IActivityQueryAppService activity) : ControllerBase
{
    /// <summary>Gets the collection state, current calendar dates and registered tool names for filters.</summary>
    /// <param name="timeZone">The IANA time zone for currentDay, for example Asia/Shanghai; defaults to UTC.</param>
    /// <param name="cancellationToken">Cancels request processing.</param>
    /// <returns>The collection state, UTC and requested-zone dates, and tool names.</returns>
    /// <response code="200">The availability metadata was returned.</response>
    /// <response code="400">The requested time zone is invalid (InvalidResourceQuery).</response>
    /// <response code="503">The database is unavailable or installation is incomplete.</response>
    [HttpGet("availability")]
    [ProducesResponseType<ActivityAvailability>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ActivityAvailability>> GetAvailabilityAsync([FromQuery] string? timeZone, CancellationToken cancellationToken) =>
        Ok(await activity.GetAvailabilityAsync(timeZone, cancellationToken));

    /// <summary>Lists MCP calls in descending start time, trace ID and span ID order.</summary>
    /// <param name="filters">The optional calendar day range and IANA time zone, access key, agent source, tool name, outcome and returned knowledge scope.</param>
    /// <param name="pagination">The one-based page (1–100000) and page size (1–60, default 12).</param>
    /// <param name="cancellationToken">Cancels request processing.</param>
    /// <returns>The matching call page and date coverage.</returns>
    /// <response code="200">The call page and date coverage were returned.</response>
    /// <response code="400">A query parameter is invalid (InvalidResourceQuery; InvalidRequest for model binding).</response>
    /// <response code="404">The selected knowledge is missing or not visible (contextNotFound or documentNotFound).</response>
    /// <response code="503">The database is unavailable or installation is incomplete.</response>
    /// <remarks>Use fromDay/toDay as a paired calendar interval (inclusive/exclusive) in timeZone (IANA; defaults to UTC). Omitting both days selects the last seven calendar days in that zone, including today. accessKeyId and toolName match exactly; agentSource=unknown selects calls with no source. outcome is succeeded, failed or canceled. Supply knowledgeType (context or document) and knowledgeId (UUID) together to select calls that returned that knowledge before asOf. Only with that pair may version be supplied: all is the default, and documents also accept unknown or a 64-digit hexadecimal SHA-256 hash. Dates and ordering always use the call start, even if the return was on another UTC day. The page includes asOf and collection coverage.</remarks>
    [HttpGet]
    [ProducesResponseType<DatedActivityPage<AgentCallSummary>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<DatedActivityPage<AgentCallSummary>>> ListAsync([FromQuery] AgentCallFilters filters,
        [FromQuery] PaginationQuery pagination, CancellationToken cancellationToken) =>
        Ok(await activity.ListCallsAsync(filters, pagination, cancellationToken));

    /// <summary>Gets a recorded MCP call and its optional failure category.</summary>
    /// <param name="traceId">The nonzero 32-digit lowercase W3C trace ID.</param>
    /// <param name="spanId">The nonzero 16-digit lowercase W3C span ID.</param>
    /// <param name="cancellationToken">Cancels request processing.</param>
    /// <returns>The recorded call detail.</returns>
    /// <response code="200">The call was found.</response>
    /// <response code="400">A trace or span ID is malformed (InvalidResourceQuery).</response>
    /// <response code="404">No call with that identifier exists (agentCallNotFound).</response>
    /// <response code="503">The database is unavailable or installation is incomplete.</response>
    /// <remarks>Both IDs refer to a recorded span, not a database UUID. accessKey.label is the current display name if the key still exists.</remarks>
    [HttpGet("{traceId}/{spanId}")]
    [ProducesResponseType<AgentCallDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<AgentCallDetail>> GetAsync([FromRoute] string traceId, [FromRoute] string spanId, CancellationToken cancellationToken) =>
        Ok(await activity.GetCallAsync(ParseIdentity(traceId, spanId), cancellationToken));

    /// <summary>Lists the knowledge returned by a recorded call across all workspaces.</summary>
    /// <param name="traceId">The nonzero 32-digit lowercase W3C trace ID.</param>
    /// <param name="spanId">The nonzero 16-digit lowercase W3C span ID.</param>
    /// <param name="pagination">The one-based page (1–100000) and page size (1–60, default 12).</param>
    /// <param name="cancellationToken">Cancels request processing.</param>
    /// <returns>The delivery page for the requested call.</returns>
    /// <response code="200">The delivery page was returned, possibly empty.</response>
    /// <response code="400">A trace/span ID or pagination parameter is invalid (InvalidResourceQuery; InvalidRequest for model binding).</response>
    /// <response code="404">No call with that identifier exists (agentCallNotFound).</response>
    /// <response code="503">The database is unavailable or installation is incomplete.</response>
    /// <remarks>Event identities are scoped to the call. eventIndex is the zero-based position in the span, not a separate resource ID.</remarks>
    [HttpGet("{traceId}/{spanId}/deliveries")]
    [ProducesResponseType<ActivityPage<KnowledgeDelivery>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ActivityPage<KnowledgeDelivery>>> ListDeliveriesAsync([FromRoute] string traceId, [FromRoute] string spanId,
        [FromQuery] PaginationQuery pagination, CancellationToken cancellationToken) =>
        Ok(await activity.ListCallDeliveriesAsync(ParseIdentity(traceId, spanId), pagination, cancellationToken));

    private static SpanIdentity ParseIdentity(string traceId, string spanId)
    {
        if (!SpanIdentity.IsValidTraceId(traceId)) throw InvalidId("traceId");
        if (!SpanIdentity.IsValidSpanId(spanId)) throw InvalidId("spanId");
        return new(Convert.FromHexString(traceId), Convert.FromHexString(spanId));
    }

    private static ContextDepotApplicationException InvalidId(string field) => new(ApplicationErrorCodes.InvalidResourceQuery,
        new Dictionary<string, string[]> { [field] = [ApplicationErrorCodes.InvalidResourceQuery] });
}
