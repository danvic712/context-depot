using ContextDepot.Application.Reviews;
using ContextDepot.Application.Reviews.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace ContextDepot.Controllers;

/// <summary>Trusted Web review of structured knowledge. Not a public MCP surface.</summary>
[ApiController]
[Route("api/contexts/reviews")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType(400)]
[ProducesResponseType(403)]
[ProducesResponseType(404)]
[ProducesResponseType(409)]
[ProducesResponseType(503)]
public sealed class KnowledgeReviewsController(KnowledgeReviewAppService service) : ControllerBase
{
    /// <summary>Count due issues and optionally include up to three safe titles.</summary>
    /// <param name="request">Count due issues and optionally include up to three safe titles.</param>
    /// <param name="ct">Request cancellation.</param>
    /// <returns>Authorized review summary.</returns>
    /// <response code="200">Count due issues and optionally include up to three safe titles.</response>
    /// <response code="400">Invalid input or cursor.</response>
    /// <response code="403">Management access required.</response>
    /// <response code="404">Resource unavailable.</response>
    /// <response code="409">Refresh a changed or expired revision.</response>
    /// <response code="503">Storage unavailable.</response>
    [HttpGet("summary")]
    [ProducesResponseType(typeof(ReviewSummary), 200)]
    public Task<ReviewSummary> SummaryAsync([FromQuery] ReviewFilter request, CancellationToken ct) =>
        service.SummaryAsync(request, ct);

    /// <summary>List authorized issues in priority order using a filter-bound cursor.</summary>
    /// <param name="request">List authorized issues in priority order using a filter-bound cursor.</param>
    /// <param name="ct">Request cancellation.</param>
    /// <returns>Authorized review page.</returns>
    /// <response code="200">List authorized issues in priority order using a filter-bound cursor.</response>
    /// <response code="400">Invalid input or cursor.</response>
    /// <response code="403">Management access required.</response>
    /// <response code="404">Resource unavailable.</response>
    /// <response code="409">Refresh a changed or expired revision.</response>
    /// <response code="503">Storage unavailable.</response>
    [HttpGet]
    [ProducesResponseType(typeof(ReviewPage), 200)]
    public Task<ReviewPage> ListAsync([FromQuery] ReviewFilter request, CancellationToken ct) =>
        service.ListAsync(request, ct);

    /// <summary>Inspect matching records, evidence and permitted actions.</summary>
    /// <param name="id">Issue identifier in the trusted management scope.</param>
    /// <param name="targetId">Optional selected record in the same workspace.</param>
    /// <param name="ct">Request cancellation.</param>
    /// <returns>Authorized review detail.</returns>
    /// <response code="200">Inspect matching records, evidence and permitted actions.</response>
    /// <response code="400">Invalid input or cursor.</response>
    /// <response code="403">Management access required.</response>
    /// <response code="404">Resource unavailable.</response>
    /// <response code="409">Refresh a changed or expired revision.</response>
    /// <response code="503">Storage unavailable.</response>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ReviewDetail), 200)]
    public Task<ReviewDetail> DetailAsync(Guid id, [FromQuery] Guid? targetId, CancellationToken ct) =>
        service.DetailAsync(id, targetId, ct);

    /// <summary>Flag a current record for manual review.</summary>
    /// <param name="request">Flag a current record for manual review.</param>
    /// <param name="ct">Request cancellation.</param>
    /// <returns>Authorized review reported.</returns>
    /// <response code="200">Flag a current record for manual review.</response>
    /// <response code="400">Invalid input or cursor.</response>
    /// <response code="403">Management access required.</response>
    /// <response code="404">Resource unavailable.</response>
    /// <response code="409">Refresh a changed or expired revision.</response>
    /// <response code="503">Storage unavailable.</response>
    [HttpPost("reports")]
    [ProducesResponseType(typeof(ReviewReported), 200)]
    public Task<ReviewReported> ReportAsync([FromBody] ReviewReport request, CancellationToken ct) =>
        service.ReportAsync(request, ct);

    /// <summary>Compare up to fifty records at one workspace revision.</summary>
    /// <param name="request">Compare up to fifty records at one workspace revision.</param>
    /// <param name="ct">Request cancellation.</param>
    /// <returns>Authorized review batch.</returns>
    /// <response code="200">Compare up to fifty records at one workspace revision.</response>
    /// <response code="400">Invalid input or cursor.</response>
    /// <response code="403">Management access required.</response>
    /// <response code="404">Resource unavailable.</response>
    /// <response code="409">Refresh a changed or expired revision.</response>
    /// <response code="503">Storage unavailable.</response>
    [HttpPost("scans")]
    [ProducesResponseType(typeof(ReviewBatch), 200)]
    public Task<ReviewBatch> ScanAsync([FromBody] ReviewScan request, CancellationToken ct) =>
        service.ScanAsync(request, ct);

    /// <summary>Preview the proposed change without writing knowledge.</summary>
    /// <param name="id">Issue identifier in the trusted management scope.</param>
    /// <param name="request">Preview the proposed change without writing knowledge.</param>
    /// <param name="ct">Request cancellation.</param>
    /// <returns>Authorized review preview.</returns>
    /// <response code="200">Preview the proposed change without writing knowledge.</response>
    /// <response code="400">Invalid input or cursor.</response>
    /// <response code="403">Management access required.</response>
    /// <response code="404">Resource unavailable.</response>
    /// <response code="409">Refresh a changed or expired revision.</response>
    /// <response code="503">Storage unavailable.</response>
    [HttpPost("{id:guid}/preview")]
    [ProducesResponseType(typeof(ReviewPreview), 200)]
    public Task<ReviewPreview> PreviewAsync(Guid id, [FromBody] ReviewCommand request, CancellationToken ct) =>
        service.PreviewAsync(id, request, ct);

    /// <summary>Commit the signed preview once per request identifier.</summary>
    /// <param name="id">Issue identifier in the trusted management scope.</param>
    /// <param name="request">Commit the signed preview once per request identifier.</param>
    /// <param name="ct">Request cancellation.</param>
    /// <returns>Authorized review result.</returns>
    /// <response code="200">Commit the signed preview once per request identifier.</response>
    /// <response code="400">Invalid input or cursor.</response>
    /// <response code="403">Management access required.</response>
    /// <response code="404">Resource unavailable.</response>
    /// <response code="409">Refresh a changed or expired revision.</response>
    /// <response code="503">Storage unavailable.</response>
    [HttpPost("{id:guid}/decisions")]
    [ProducesResponseType(typeof(ReviewResult), 200)]
    public Task<ReviewResult> DecideAsync(Guid id, [FromBody] ReviewCommand request, CancellationToken ct) =>
        service.DecideAsync(id, request, ct);

}
