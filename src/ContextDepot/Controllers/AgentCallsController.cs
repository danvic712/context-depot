using ContextDepot.Application.ActivityRecords.Contracts;
using ContextDepot.Application.ActivityRecords.Dtos;
using ContextDepot.Application.Shared.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace ContextDepot.Controllers;

/// <summary>Exposes historical, authenticated MCP invocations and the knowledge they returned.</summary>
/// <param name="activity">The activity query application service.</param>
[ApiController]
[Route("api/agent-calls")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AgentCallsController(IActivityQueryAppService activity) : ControllerBase
{
    /// <summary>Gets the current collection state, UTC date and registered tool names for filters.</summary>
    /// <param name="cancellationToken">Cancels request processing.</param>
    /// <returns>The current activity collection state, UTC day and registered tool names.</returns>
    /// <response code="200">The collection state and tool names were returned.</response>
    /// <response code="503">The database is unavailable or installation is incomplete.</response>
    [HttpGet("availability")]
    [ProducesResponseType<ActivityAvailability>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ActivityAvailability>> GetAvailabilityAsync(CancellationToken cancellationToken) =>
        Ok(await activity.GetAvailabilityAsync(cancellationToken));

    /// <summary>Lists MCP calls in descending start time and call ID order.</summary>
    /// <param name="filters">The optional UTC day range, access key, agent source, tool name and outcome.</param>
    /// <param name="pagination">The one-based page (1–100000) and page size (1–60, default 12).</param>
    /// <param name="cancellationToken">Cancels request processing.</param>
    /// <returns>The matching call page and date coverage.</returns>
    /// <response code="200">The call page and date coverage were returned.</response>
    /// <response code="400">A query parameter is invalid (InvalidResourceQuery; InvalidRequest for model binding).</response>
    /// <response code="503">The database is unavailable or installation is incomplete.</response>
    [HttpGet]
    [ProducesResponseType<DatedActivityPage<AgentCallSummary>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<DatedActivityPage<AgentCallSummary>>> ListAsync([FromQuery] AgentCallFilters filters,
        [FromQuery] PaginationQuery pagination, CancellationToken cancellationToken) =>
        Ok(await activity.ListCallsAsync(filters, pagination, cancellationToken));

    /// <summary>Gets a recorded MCP call and its optional failure category.</summary>
    /// <param name="callId">The recorded call identifier.</param>
    /// <param name="cancellationToken">Cancels request processing.</param>
    /// <returns>The recorded call detail.</returns>
    /// <response code="200">The call was found.</response>
    /// <response code="404">No call with that identifier exists (agentCallNotFound).</response>
    /// <response code="503">The database is unavailable or installation is incomplete.</response>
    [HttpGet("{callId:guid}")]
    [ProducesResponseType<AgentCallDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<AgentCallDetail>> GetAsync(Guid callId, CancellationToken cancellationToken) =>
        Ok(await activity.GetCallAsync(callId, cancellationToken));

    /// <summary>Lists the knowledge returned by a recorded call across all workspaces.</summary>
    /// <param name="callId">The recorded call identifier.</param>
    /// <param name="pagination">The one-based page (1–100000) and page size (1–60, default 12).</param>
    /// <param name="cancellationToken">Cancels request processing.</param>
    /// <returns>The delivery page for the requested call.</returns>
    /// <response code="200">The delivery page was returned, possibly empty.</response>
    /// <response code="400">A pagination parameter is invalid (InvalidResourceQuery; InvalidRequest for model binding).</response>
    /// <response code="404">No call with that identifier exists (agentCallNotFound).</response>
    /// <response code="503">The database is unavailable or installation is incomplete.</response>
    [HttpGet("{callId:guid}/deliveries")]
    [ProducesResponseType<ActivityPage<KnowledgeDelivery>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ActivityPage<KnowledgeDelivery>>> ListDeliveriesAsync(Guid callId,
        [FromQuery] PaginationQuery pagination, CancellationToken cancellationToken) =>
        Ok(await activity.ListCallDeliveriesAsync(callId, pagination, cancellationToken));
}
