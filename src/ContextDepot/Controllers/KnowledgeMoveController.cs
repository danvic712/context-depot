using ContextDepot.Application.Contexts.Dtos;
using ContextDepot.Application.Contexts;
using Microsoft.AspNetCore.Mvc;

namespace ContextDepot.Controllers;

/// <summary>Moves individual resources between workspaces with trusted Web management access.</summary>
[ApiController]
[ProducesResponseType(StatusCodes.Status204NoContent)]
[ProducesResponseType(StatusCodes.Status400BadRequest)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
[ProducesResponseType(StatusCodes.Status404NotFound)]
[ProducesResponseType(StatusCodes.Status409Conflict)]
public sealed class KnowledgeMoveController(KnowledgeMoveService service) : ControllerBase
{
    /// <summary>Move one active context, clearing workspace-specific evidence and reviews.</summary>
    /// <param name="id">Active context identifier.</param>
    /// <param name="move">Destination and reader revision. Set confirmCleanup to true to consent to removing related evidence, reviews and version links.</param>
    /// <param name="ct">Request cancellation token.</param>
    /// <returns>An empty response on success.</returns>
    /// <response code="204">The transfer completed.</response>
    /// <response code="400">InvalidResourceQuery. Required revision or transfer inputs are missing.</response>
    /// <response code="403">Trusted Web management access is required.</response>
    /// <response code="404">ContextNotFound or WorkspaceNotFound.</response>
    /// <response code="409">KnowledgeMoveSourceChanged, KnowledgeMoveDuplicate or KnowledgeMoveConflict. Refresh the source or choose another destination.</response>
    /// <remarks>Requires X-ContextDepot-Management: web. Set confirmCleanup to true to consent to removing related evidence, reviews and version links. Returns 409 for stale revisions, the current workspace or an occupied active key.</remarks>
    [HttpPost("api/contexts/{id:guid}/move")]
    public async Task<IActionResult> MoveContextAsync(Guid id, [FromBody] KnowledgeMove move, CancellationToken ct)
    {
        await service.MoveAsync(id, move, false, ct);
        return NoContent();
    }

    /// <summary>Move one Markdown document and its chunks, preserving its relative path.</summary>
    /// <param name="id">Active document identifier.</param>
    /// <param name="move">Destination and reader revision. Supply the canonical contentHash from the preview.</param>
    /// <param name="ct">Request cancellation token.</param>
    /// <returns>An empty response on success.</returns>
    /// <response code="204">The transfer completed.</response>
    /// <response code="400">InvalidResourceQuery. Required revision or transfer inputs are missing.</response>
    /// <response code="403">Trusted Web management access is required.</response>
    /// <response code="404">DocumentNotFound or WorkspaceNotFound.</response>
    /// <response code="409">KnowledgeMoveSourceChanged, KnowledgeMoveDestinationOccupied, KnowledgeMoveSourceOutOfSync, KnowledgeMoveRecoveryPending or KnowledgeMoveConflict. Check the source revision and recovery state before retrying.</response>
    /// <remarks>Requires X-ContextDepot-Management: web. Supply the canonical contentHash from the preview. A changed source or occupied path returns 409.</remarks>
    [HttpPost("api/documents/{id:guid}/move")]
    public async Task<IActionResult> MoveDocumentAsync(Guid id, [FromBody] KnowledgeMove move, CancellationToken ct)
    {
        await service.MoveAsync(id, move, true, ct);
        return NoContent();
    }
}
