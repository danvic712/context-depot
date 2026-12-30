using ContextDepot.Application.ActivityRecords;
using ContextDepot.Application.ActivityRecords.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace ContextDepot.Controllers;

/// <summary>Reads capture diagnostics. Only separately authorized evidence requests can return excerpts.</summary>
[ApiController]
[Route("api/activity/capture-sessions")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(400)]
[ProducesResponseType<ProblemDetails>(403)]
[ProducesResponseType<ProblemDetails>(404)]
[ProducesResponseType<ProblemDetails>(503)]
public sealed class CaptureActivityController(CaptureActivityAppService service) : ControllerBase
{
    /// <summary>Inspect or resolve a pending workspace choice for one retained turn.</summary>
    /// <param name="request">Protected turn, operation and optional existing target.</param>
    /// <param name="ct">Request cancellation token.</param>
    /// <returns>Inspection returns authorized choices, optional local topic fragments and a unique project hint. Mutations return only a receipt. Acceptance does not imply saved knowledge.</returns>
    /// <response code="200">The operation was evaluated.</response>
    /// <response code="400">Invalid operation or references.</response>
    /// <response code="403">Management access required.</response>
    /// <response code="404">Turn, grant or confirmation unavailable.</response>
    /// <response code="503">Storage unavailable.</response>
    [HttpPost("turn/workspace")]
    [ProducesResponseType<WorkspaceRecoveryResult>(200)]
    public Task<WorkspaceRecoveryResult> RecoverAsync([FromBody] WorkspaceRecoveryRequest request, CancellationToken ct) =>
        service.RecoverAsync(request, ct);

    /// <summary>Gets live progress or the retained, redacted outcome of a capture call.</summary>
    /// <remarks>Returns a live turn only inside retention. Archived outcomes contain no evidence.</remarks>
    /// <param name="traceId">The 32-character lowercase hexadecimal trace ID.</param>
    /// <param name="spanId">The 16-character lowercase hexadecimal span ID.</param>
    /// <param name="ct">The request cancellation token.</param>
    /// <returns>Results visible to the current caller, with timestamps in UTC.</returns>
    /// <response code="200">The query succeeded. Restricted data is omitted.</response>
    /// <response code="400">The request parameters are invalid.</response>
    /// <response code="403">The request failed the management access checks.</response>
    /// <response code="404">The call or reference is no longer available.</response>
    /// <response code="503">The database is temporarily unavailable.</response>
    [HttpGet("/api/agent-calls/{traceId}/{spanId}/capture")]
    [ProducesResponseType<CaptureActivityDetail>(200)]
    public Task<CaptureActivityDetail> CallAsync(string traceId, string spanId, CancellationToken ct) =>
        service.CallAsync(traceId, spanId, ct);

    /// <summary>Lists visible sessions by local acceptance date, key, source, workspace, outcome and reasons.</summary>
    /// <remarks>The optional overview precedes result and reason filters. Repeated reasons match any selected code on the same turn. Session references are short-lived.</remarks>
    /// <param name="query">The local date range, session filters and pagination options.</param>
    /// <param name="ct">The request cancellation token.</param>
    /// <returns>Results visible to the current caller, with timestamps in UTC.</returns>
    /// <response code="200">The query succeeded. Restricted data is omitted.</response>
    /// <response code="400">The request parameters are invalid.</response>
    /// <response code="403">The request failed the management access checks.</response>
    /// <response code="404">The call or reference is no longer available.</response>
    /// <response code="503">The database is temporarily unavailable.</response>
    [HttpGet]
    [ProducesResponseType<CaptureActivityPage<CaptureSessionView>>(200)]
    public Task<CaptureActivityPage<CaptureSessionView>> SessionsAsync([FromQuery] CaptureSessionQuery query, CancellationToken ct) =>
        service.SessionsAsync(query, ct);

    /// <summary>Lists visible turns and optionally locates the page containing a specific turn.</summary>
    /// <remarks>Requires the X-ContextDepot-Management header set to web.</remarks>
    /// <param name="query">The session reference, pagination options and optional turn to focus.</param>
    /// <param name="ct">The request cancellation token.</param>
    /// <returns>Results visible to the current caller, with timestamps in UTC.</returns>
    /// <response code="200">The query succeeded. Restricted data is omitted.</response>
    /// <response code="400">The request parameters are invalid.</response>
    /// <response code="403">The request failed the management access checks.</response>
    /// <response code="404">The call or reference is no longer available.</response>
    /// <response code="503">The database is temporarily unavailable.</response>
    [HttpPost("turns")]
    [ProducesResponseType<CaptureActivityPage<CaptureTurnView>>(200)]
    public Task<CaptureActivityPage<CaptureTurnView>> TurnsAsync([FromBody] CaptureTurnsQuery query, CancellationToken ct) =>
        service.TurnsAsync(query, ct);

    /// <summary>Gets a visible turn and its candidate decisions.</summary>
    /// <remarks>Requires the X-ContextDepot-Management header set to web.</remarks>
    /// <param name="query">The short-lived turn reference from a visible turn.</param>
    /// <param name="ct">The request cancellation token.</param>
    /// <returns>Results visible to the current caller, with timestamps in UTC.</returns>
    /// <response code="200">The query succeeded. Restricted data is omitted.</response>
    /// <response code="400">The request parameters are invalid.</response>
    /// <response code="403">The request failed the management access checks.</response>
    /// <response code="404">The call or reference is no longer available.</response>
    /// <response code="503">The database is temporarily unavailable.</response>
    [HttpPost("turn")]
    [ProducesResponseType<CaptureActivityDetail>(200)]
    public Task<CaptureActivityDetail> TurnAsync([FromBody] CaptureTurnQuery query, CancellationToken ct) =>
        service.TurnAsync(query, ct);

    /// <summary>Reads minimal evidence for one committed candidate.</summary>
    /// <remarks>Requires the X-ContextDepot-Management header set to web.</remarks>
    /// <param name="query">A short-lived reference from the authorized parent view.</param>
    /// <param name="ct">The request cancellation token.</param>
    /// <returns>Results visible to the current caller, with timestamps in UTC.</returns>
    /// <response code="200">The query succeeded. Restricted data is omitted.</response>
    /// <response code="400">The request parameters are invalid.</response>
    /// <response code="403">The request failed the management access checks.</response>
    /// <response code="404">The call or reference is no longer available.</response>
    /// <response code="503">The database is temporarily unavailable.</response>
    [HttpPost("turn/candidate")]
    [ProducesResponseType<CaptureEvidenceView>(200)]
    public Task<CaptureEvidenceView> CandidateAsync([FromBody] CaptureCandidateQuery query, CancellationToken ct) =>
        service.CandidateAsync(query, ct);

    /// <summary>Reads a related knowledge entry after checking current access.</summary>
    /// <remarks>Requires the X-ContextDepot-Management header set to web.</remarks>
    /// <param name="query">A short-lived reference from the authorized parent view.</param>
    /// <param name="ct">The request cancellation token.</param>
    /// <returns>Results visible to the current caller, with timestamps in UTC.</returns>
    /// <response code="200">The query succeeded. Restricted data is omitted.</response>
    /// <response code="400">The request parameters are invalid.</response>
    /// <response code="403">The request failed the management access checks.</response>
    /// <response code="404">The call or reference is no longer available.</response>
    /// <response code="503">The database is temporarily unavailable.</response>
    [HttpPost("turn/related")]
    [ProducesResponseType<CaptureEvidenceView>(200)]
    public Task<CaptureEvidenceView> RelatedAsync([FromBody] CaptureRelatedQuery query, CancellationToken ct) =>
        service.RelatedAsync(query, ct);

    /// <summary>Discover one authorized candidate group without changing knowledge.</summary>
    /// <param name="request">Purpose-bound reference and confirmation identifier when submitting.</param>
    /// <param name="ct">Request cancellation token.</param>
    /// <returns>The discovery receipt or authorized destination.</returns>
    /// <response code="200">The operation succeeded.</response>
    /// <response code="400">Invalid request shape.</response>
    /// <response code="403">Management access required.</response>
    /// <response code="404">Reference or evidence unavailable.</response>
    /// <response code="409">The candidate basis has changed.</response>
    /// <response code="503">Storage temporarily unavailable.</response>
    [HttpPost("/api/contexts/reviews/from-capture")]
    [ProducesResponseType<CaptureReviewResponse>(200)]
    [ProducesResponseType<ProblemDetails>(409)]
    public Task<CaptureReviewResponse> SubmitReviewAsync([FromBody] CaptureReviewRequest request, CancellationToken ct) =>
        service.ReviewAsync(request, false, ct);

    /// <summary>Resolve a short-lived review link under current source grants.</summary>
    /// <param name="request">Purpose-bound reference and confirmation identifier when submitting.</param>
    /// <param name="ct">Request cancellation token.</param>
    /// <returns>The discovery receipt or authorized destination.</returns>
    /// <response code="200">The operation succeeded.</response>
    /// <response code="400">Invalid request shape.</response>
    /// <response code="403">Management access required.</response>
    /// <response code="404">Reference or evidence unavailable.</response>
    /// <response code="409">The candidate basis has changed.</response>
    /// <response code="503">Storage temporarily unavailable.</response>
    [HttpPost("/api/contexts/reviews/resolve-capture")]
    [ProducesResponseType<CaptureReviewResponse>(200)]
    [ProducesResponseType<ProblemDetails>(409)]
    public Task<CaptureReviewResponse> ResolveReviewAsync([FromBody] CaptureReviewRequest request, CancellationToken ct) =>
        service.ReviewAsync(request, true, ct);
}
