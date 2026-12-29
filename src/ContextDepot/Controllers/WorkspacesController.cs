using ContextDepot.Application.Overview;
using ContextDepot.Application.Documents;
using ContextDepot.Application.Documents.Dtos;
using ContextDepot.Application.Workspaces;
using ContextDepot.Application.Workspaces.Contracts;
using ContextDepot.Application.Workspaces.Dtos;
using ContextDepot.Application.Shared.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace ContextDepot.Controllers;

/// <summary>
/// Provides authorized workspace browsing, knowledge listings and workspace creation.
/// </summary>
/// <param name="service">
/// The application service used for recent collections and workspace creation.
/// </param>
/// <param name="browser">
/// The application service used for authorized workspace browsing.
/// </param>
/// <param name="documents">
/// The application service used for trusted archive management.
/// </param>
[ApiController]
[Route("api/workspaces")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class WorkspacesController(OverviewAppService service, WorkspaceBrowserAppService browser,
    DocumentManagementAppService documents) : ControllerBase
{
    /// <summary>Read project routing metadata for an existing workspace.</summary>
    /// <param name="id">Authorized workspace identifier.</param>
    /// <param name="secrets">Application safety policy.</param>
    /// <param name="ct">Request cancellation token.</param>
    /// <returns>Confirmed aliases, description and last update time.</returns>
    /// <response code="200">Current metadata.</response>
    /// <response code="403">Management access required.</response>
    /// <response code="404">Workspace unavailable.</response>
    [HttpGet("{id:guid}/project")]
    [ProducesResponseType<ProjectAssociation>(200)]
    [ProducesResponseType<ProblemDetails>(403)]
    [ProducesResponseType<ProblemDetails>(404)]
    public Task<ProjectAssociation> GetProjectAsync(Guid id,
        [FromServices] Application.Shared.Safety.Contracts.ISecretDetector secrets, CancellationToken ct)
    {
        Middlewares.WebManagementRequestGuard.RequireManagementRequest(HttpContext);
        return browser.ProjectAsync(id, null, secrets, ct);
    }

    /// <summary>Replace confirmed aliases and description for this workspace.</summary>
    /// <remarks>Requires X-ContextDepot-Management set to web. Empty aliases remove all associations.</remarks>
    /// <param name="id">Authorized workspace identifier.</param>
    /// <param name="change">New values and previous update timestamp.</param>
    /// <param name="secrets">Application safety policy.</param>
    /// <param name="ct">Request cancellation token.</param>
    /// <returns>Updated workspace routing metadata.</returns>
    /// <response code="200">Changes saved.</response>
    /// <response code="400">Invalid or unsafe metadata.</response>
    /// <response code="403">Management access required.</response>
    /// <response code="404">Workspace unavailable.</response>
    /// <response code="409">Workspace changed. Reload before saving.</response>
    [HttpPut("{id:guid}/project")]
    [ProducesResponseType<ProjectAssociation>(200)]
    [ProducesResponseType<ProblemDetails>(400)]
    [ProducesResponseType<ProblemDetails>(403)]
    [ProducesResponseType<ProblemDetails>(404)]
    [ProducesResponseType<ProblemDetails>(409)]
    public Task<ProjectAssociation> SaveProjectAsync(Guid id, [FromBody] ProjectAssociation change,
        [FromServices] Application.Shared.Safety.Contracts.ISecretDetector secrets, CancellationToken ct)
    {
        Middlewares.WebManagementRequestGuard.RequireManagementRequest(HttpContext);
        return browser.ProjectAsync(id, change, secrets, ct);
    }

    /// <summary>
    /// Finds spaces matching the requested conditions within the current authorization scope.
    /// </summary>
    /// <param name="request">
    /// Scope, keyword, content filters, update bounds, ordering and pagination.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels request processing.
    /// </param>
    /// <returns>
    /// The requested page and total number of matching spaces.
    /// </returns>
    /// <remarks>
    /// Filters are applied before counting and pagination. Date endpoints are inclusive at the start and exclusive at the end.
    /// </remarks>
    [HttpGet("browse")]
    public async Task<ActionResult<WorkspaceDirectory>> BrowseAsync([FromQuery] WorkspaceDirectoryQuery request,
        CancellationToken cancellationToken) => Ok(await browser.BrowseAsync(request, cancellationToken));

    /// <summary>
    /// Opens a workspace visible to the current caller.
    /// </summary>
    /// <param name="id">
    /// The workspace identifier.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels request processing.
    /// </param>
    /// <returns>
    /// The workspace information and navigable ancestors.
    /// </returns>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<WorkspaceDetail>> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Ok(await browser.GetAsync(id, cancellationToken));

    /// <summary>
    /// Lists valid contexts and active documents saved directly to a workspace.
    /// </summary>
    /// <param name="id">
    /// The workspace identifier.
    /// </param>
    /// <param name="request">
    /// The one-based pagination request.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels request processing.
    /// </param>
    /// <returns>
    /// A page of knowledge with its total count.
    /// </returns>
    [HttpGet("{id:guid}/knowledge")]
    public async Task<ActionResult<WorkspaceKnowledge>> ListKnowledgeAsync(Guid id, [FromQuery] PaginationQuery request,
        CancellationToken cancellationToken) => Ok(await browser.ListKnowledgeAsync(id, request, cancellationToken));

    /// <summary>
    /// Lists archived canonical documents in the selected workspace.
    /// </summary>
    /// <param name="id">
    /// The workspace identifier.
    /// </param>
    /// <param name="request">
    /// The one-based pagination request supplied in the query string.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels the asynchronous operation.
    /// </param>
    /// <returns>
    /// A task whose result contains a consistent archive page and its total count.
    /// </returns>
    /// <remarks>
    /// Requires trusted Web management access; archived documents are excluded from ordinary retrieval.
    /// </remarks>
    /// <response code="200">
    /// The archive page was loaded.
    /// </response>
    /// <response code="400">
    /// The pagination request is invalid.
    /// </response>
    /// <response code="403">
    /// Trusted Web management access is required.
    /// </response>
    /// <response code="404">
    /// The workspace does not exist in the current scope.
    /// </response>
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [HttpGet("{id:guid}/archived-documents")]
    public async Task<ActionResult<ArchivedDocumentPage>> ListArchivedDocumentsAsync(Guid id, [FromQuery] PaginationQuery request,
        CancellationToken cancellationToken)
    {
        Middlewares.WebManagementRequestGuard.RequireManagementRequest(HttpContext);
        return Ok(await documents.ListArchivedAsync(id, request, cancellationToken));
    }

    /// <summary>
    /// Lists recently active workspaces for the home overview.
    /// </summary>
    /// <param name="cancellationToken">
    /// Cancels request processing.
    /// </param>
    /// <param name="limit">
    /// The number of spaces requested, from 1 to 8.
    /// </param>
    /// <param name="sort">
    /// The supported overview order, descending activity time.
    /// </param>
    /// <returns>
    /// The recent workspaces and an indication of whether more are available.
    /// </returns>
    [HttpGet]
    public async Task<ActionResult<ResourceCollection<WorkspaceSummary>>> ListAsync(
        CancellationToken cancellationToken, [FromQuery] int limit = 3, [FromQuery] string sort = "-activityAt") =>
        Ok(await service.ListWorkspacesAsync(limit, sort, cancellationToken));

    /// <summary>
    /// Creates a root workspace.
    /// </summary>
    /// <param name="request">
    /// The workspace name, path and optional description.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels request processing.
    /// </param>
    /// <returns>
    /// The created workspace and its resource location.
    /// </returns>
    [HttpPost]
    public async Task<ActionResult<WorkspaceSummary>> CreateAsync(CreateWorkspaceRequest request, CancellationToken cancellationToken)
    {
        var result = await service.CreateWorkspaceAsync(request, cancellationToken);
        return Created($"/api/workspaces/{result.Id}", result);
    }

    /// <summary>Counts workspaces, contexts and documents in a workspace subtree before irreversible deletion.</summary>
    /// <param name="id">The root of the subtree.</param>
    /// <param name="workspaces">The workspace management service.</param>
    /// <param name="cancellationToken">Cancels the preview.</param>
    /// <returns>Scope, totals and a revision required for deletion.</returns>
    /// <response code="200">The current deletion preview.</response>
    /// <response code="403">Trusted management access is required.</response>
    /// <response code="404">The workspace does not exist.</response>
    /// <response code="500">The server could not process the workspace or its Markdown files.</response>
    /// <response code="503">The database or installation is unavailable.</response>
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    [HttpGet("{id:guid}/deletion-preview")]
    [ProducesResponseType<WorkspaceDeletionPreview>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<WorkspaceDeletionPreview>> PreviewDeletionAsync(Guid id,
        [FromServices] IWorkspaceAppService workspaces, CancellationToken cancellationToken)
    {
        Middlewares.WebManagementRequestGuard.RequireManagementRequest(HttpContext);
        return Ok(await workspaces.PreviewDeletionAsync(id, cancellationToken));
    }

    /// <summary>Permanently deletes the reviewed workspace subtree and its contents.</summary>
    /// <param name="revision">The revision returned by the deletion preview.</param>
    /// <param name="id">The workspace identifier.</param>
    /// <param name="workspaces">The workspace management service.</param>
    /// <param name="cancellationToken">Cancels request processing.</param>
    /// <returns>No content after deletion.</returns>
    /// <response code="400">The required revision is missing or blank.</response>
    /// <response code="204">The workspace was deleted.</response>
    /// <response code="403">Trusted management access is required.</response>
    /// <response code="404">The workspace does not exist.</response>
    /// <response code="409">The subtree changed after preview.</response>
    /// <response code="500">The server could not process the workspace or its Markdown files.</response>
    /// <response code="503">The database or installation is unavailable.</response>
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    [HttpDelete("{id:guid}")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteAsync(Guid id, [FromQuery, System.ComponentModel.DataAnnotations.Required] string revision,
        [FromServices] IWorkspaceAppService workspaces,
        CancellationToken cancellationToken)
    {
        Middlewares.WebManagementRequestGuard.RequireManagementRequest(HttpContext);
        await workspaces.DeleteAsync(id, revision, cancellationToken);
        return NoContent();
    }

    /// <summary>Creates a child workspace directly under the specified parent workspace.</summary>
    /// <param name="id">The parent workspace identifier.</param>
    /// <param name="request">The child workspace name, slug and optional description.</param>
    /// <param name="cancellationToken">Cancels request processing.</param>
    /// <returns>The created child workspace and its resource location.</returns>
    [HttpPost("{id:guid}/children")]
    public async Task<ActionResult<WorkspaceSummary>> CreateChildAsync(Guid id, CreateWorkspaceRequest request,
        CancellationToken cancellationToken)
    {
        Middlewares.WebManagementRequestGuard.RequireManagementRequest(HttpContext);
        var parent = await browser.GetAsync(id, cancellationToken);
        var result = await service.CreateWorkspaceAsync(request, cancellationToken, parent.Workspace);
        return Created($"/api/workspaces/{result.Id}", result);
    }
}
