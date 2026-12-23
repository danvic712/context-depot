using ContextDepot.Application.Settings;
using ContextDepot.Application.Settings.Contracts;
using ContextDepot.Application.Settings.Dtos;
using ContextDepot.Application.Telemetry.Contracts;
using ContextDepot.Application.Telemetry.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace ContextDepot.Controllers;

/// <summary>
/// Provides application settings, model service configuration and access key management.
/// </summary>
/// <param name="accessKeys">
/// The application service used to manage access keys and their workspace permissions.
/// </param>
/// <param name="inference">
/// The application service used to manage model routes and provider connections.
/// </param>
/// <param name="overview">
/// The application service used to load the settings overview.
/// </param>
/// <param name="agentSessions">
/// The application service used to read and update session memory settings.
/// </param>
[ApiController]
[Route("api/settings")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SettingsController(IAccessKeyAppService accessKeys, InferenceSettingsAppService inference, SettingsOverviewAppService overview, AgentSessionSettingsAppService agentSessions) : ControllerBase
{
    /// <summary>Reads outcome counts for paired, still-authorized session turns.</summary>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The snapshot time, capture status and, when enabled, counts for turns and candidates over the last 24 hours.</returns>
    /// <response code="200">The current outcomes snapshot without conversation content.</response>
    /// <remarks>Errors include a stable code and a traceId for support. withoutCreatedBreakdown partitions turns.withoutCreated by reuse and exclusion. Counts are omitted when capture is disabled.</remarks>
    /// <response code="403">SettingsForbidden. Cross-site requests and MCP access keys are rejected.</response>
    /// <response code="503">DatabaseUnavailable on query failure or timeout. SetupRequired or SetupUnavailable during installation.</response>
    [HttpGet("agent-sessions/outcomes")]
    [ProducesResponseType<CaptureOutcomeSnapshot>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<ActionResult<CaptureOutcomeSnapshot>> GetOutcomesAsync(CancellationToken cancellationToken) =>
        Ok(await agentSessions.GetOutcomesAsync(cancellationToken));

    /// <summary>Reads processing counts for paired, still-authorized session turns.</summary>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The snapshot time, capture status and, when enabled, counts for the three turn states.</returns>
    /// <response code="200">The current processing snapshot without conversation content.</response>
    /// <response code="403">The request does not satisfy management access restrictions.</response>
    /// <response code="503">The service or database is temporarily unavailable.</response>
    [HttpGet("agent-sessions/processing")]
    [ProducesResponseType<CaptureProcessingSnapshot>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<CaptureProcessingSnapshot>> GetProcessingAsync(CancellationToken cancellationToken) =>
        Ok(await agentSessions.GetProcessingAsync(cancellationToken));

    /// <summary>Reads the global OTLP Traces and Metrics settings.</summary>
    /// <param name="telemetry">The telemetry settings service.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The stored preferences and revision, without the credential.</returns>
    /// <remarks>Reports saved configuration, not Collector health. Does not expose the credential.</remarks>
    /// <response code="200">Returns the configuration and its current revision.</response>
    /// <response code="403">The request does not satisfy the existing settings management boundary.</response>
    /// <response code="503">The database or installation is unavailable.</response>
    [HttpGet("telemetry")]
    [ProducesResponseType<TelemetrySettings>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<TelemetrySettings>> GetTelemetryAsync(
        [FromServices] ITelemetrySettingsService telemetry, CancellationToken cancellationToken) =>
        Ok(await telemetry.GetAsync(cancellationToken));

    /// <summary>Replaces global OTLP settings without restarting the Host.</summary>
    /// <param name="request">The desired configuration and the revision it replaces.</param>
    /// <param name="telemetry">The telemetry settings service.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The saved preferences and current revision, without the credential.</returns>
    /// <remarks>Supply the current revision. Enabling requires an approved HTTPS origin and at least one signal.
    /// The OTLP/HTTP signal paths are appended to the base address. A credential can only be replaced, cleared or kept on the same endpoint.</remarks>
    /// <response code="200">Returns the saved configuration without the credential.</response>
    /// <response code="400">An endpoint, signal selection or credential action is invalid (InvalidRequest).</response>
    /// <response code="403">The request does not satisfy the existing settings management boundary.</response>
    /// <response code="409">The submitted revision is stale (SettingsConflict).</response>
    /// <response code="413">The request body exceeds 16 KiB.</response>
    /// <response code="415">The request body media type is not supported.</response>
    /// <response code="503">The database or installation is unavailable.</response>
    [HttpPut("telemetry")]
    [RequestSizeLimit(16 * 1024)]
    [ProducesResponseType<TelemetrySettings>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<TelemetrySettings>> SaveTelemetryAsync(SaveTelemetrySettingsRequest request,
        [FromServices] ITelemetrySettingsService telemetry, CancellationToken cancellationToken) =>
        Ok(await telemetry.SaveAsync(request, cancellationToken));

    /// <summary>Reads local activity collection and the knowledge-detail disclosure setting.</summary>
    /// <param name="activitySettings">The service that reads and saves the collection setting.</param>
    /// <param name="cancellationToken">Cancels request processing.</param>
    /// <returns>The stored activity settings and latest local collection change time.</returns>
    /// <response code="200">The stored setting and latest change time were returned.</response>
    /// <response code="403">The request does not satisfy the existing settings management boundary.</response>
    /// <response code="503">The database is unavailable or installation is incomplete.</response>
    /// <remarks>Both flags default to false. updatedAt is null before the first local collection change and ignores disclosure changes.</remarks>
    [HttpGet("activity-records")]
    [ProducesResponseType<ActivityCollectionSettings>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ActivityCollectionSettings>> GetActivityRecordsAsync(
        [FromServices] IActivityCollectionSettingsService activitySettings, CancellationToken cancellationToken) =>
        Ok(await activitySettings.GetAsync(cancellationToken));

    /// <summary>Updates local collection and/or disclosure without changing historical records.</summary>
    /// <param name="request">The optional local collection and knowledge-detail disclosure booleans; supply at least one.</param>
    /// <param name="activitySettings">The service that reads and saves the collection setting.</param>
    /// <param name="cancellationToken">Cancels request processing.</param>
    /// <returns>The stored activity settings and latest local collection change time.</returns>
    /// <response code="200">The settings were saved. Only a change in local collection updates its change time.</response>
    /// <response code="400">Neither setting was supplied or a value is invalid (InvalidRequest).</response>
    /// <response code="403">The request does not satisfy the existing settings management boundary.</response>
    /// <response code="415">The request body media type is not supported.</response>
    /// <response code="503">The database is unavailable or installation is incomplete.</response>
    /// <remarks>Omitted flags are unchanged. Local collection qualifies new calls; includeKnowledgeDetails is a disclosure setting and does not change locally retained details.</remarks>
    [HttpPut("activity-records")]
    [ProducesResponseType<ActivityCollectionSettings>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ActivityCollectionSettings>> SaveActivityRecordsAsync(SaveActivityCollectionRequest request,
        [FromServices] IActivityCollectionSettingsService activitySettings, CancellationToken cancellationToken) =>
        Ok(await activitySettings.SaveAsync(request, cancellationToken));

    /// <summary>
    /// Reads session memory, capture quality and review evidence switches without returning the fingerprint key.
    /// </summary>
    /// <param name="cancellationToken">
    /// Cancels request processing.
    /// </param>
    /// <returns>
    /// The stored session memory setting.
    /// </returns>
    /// <response code="200">All stored switches and the local readiness of the review evidence key.</response>
    /// <response code="403">The request is outside the settings management boundary.</response>
    /// <response code="503">Storage is unavailable or installation is incomplete.</response>
    [HttpGet("agent-sessions")]
    [ProducesResponseType<AgentSessionSettingsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<AgentSessionSettingsDto>> GetAgentSessionsAsync(CancellationToken cancellationToken) =>
        Ok(await agentSessions.GetAsync(cancellationToken));

    /// <summary>
    /// Updates one application-wide switch for session memory, capture quality or access to capture evidence in knowledge review.
    /// </summary>
    /// <param name="request">
    /// Supply exactly one boolean from the request schema. Other switches are unchanged.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels request processing.
    /// </param>
    /// <returns>
    /// The stored setting after saving and refreshing the current configuration.
    /// </returns>
    /// <response code="200">The persisted switches and local evidence readiness after publication.</response>
    /// <response code="400">InvalidRequest when zero or multiple switches are supplied, a value is invalid, or the evidence key is unavailable during enablement.</response>
    /// <response code="403">The settings management header or origin check failed.</response>
    /// <response code="415">Unsupported request body media type.</response>
    /// <response code="503">Storage is unavailable or installation is incomplete.</response>
    [HttpPut("agent-sessions")]
    [ProducesResponseType<AgentSessionSettingsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<AgentSessionSettingsDto>> SaveAgentSessionsAsync(SaveAgentSessionSettingsRequest request, CancellationToken cancellationToken) =>
        Ok(await agentSessions.SaveAsync(request, cancellationToken));

    /// <summary>
    /// Loads the storage, search and connection information displayed on the settings page.
    /// </summary>
    /// <param name="cancellationToken">
    /// Cancels request processing.
    /// </param>
    /// <returns>
    /// The settings overview.
    /// </returns>
    [HttpGet("overview")]
    public async Task<ActionResult<SettingsOverviewDto>> GetOverviewAsync(CancellationToken cancellationToken) =>
        Ok(await overview.GetAsync(cancellationToken));

    /// <summary>
    /// Lists access keys and the workspace permissions available for management.
    /// </summary>
    /// <param name="cancellationToken">
    /// Cancels request processing.
    /// </param>
    /// <returns>
    /// Access key information without full key secrets.
    /// </returns>
    [HttpGet("access-keys")]
    public async Task<ActionResult<AccessKeyListDto>> ListKeysAsync(CancellationToken cancellationToken) =>
        Ok(await accessKeys.ListAsync(cancellationToken));

    /// <summary>
    /// Creates an access key with the requested name and workspace permissions.
    /// </summary>
    /// <param name="request">
    /// The key name, workspace grants and permission to create spaces.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels request processing.
    /// </param>
    /// <returns>
    /// The created key information and its full secret, available only when issued.
    /// </returns>
    [HttpPost("access-keys")]
    public async Task<ActionResult<IssuedAccessKeyDto>> CreateKeyAsync(CreateAccessKeyRequest request, CancellationToken cancellationToken) =>
        Ok(await accessKeys.CreateAsync(request, cancellationToken));

    /// <summary>
    /// Disables an access key so it can no longer authorize requests.
    /// </summary>
    /// <param name="id">
    /// The identifier of the key to disable.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels request processing.
    /// </param>
    /// <returns>
    /// The disabled key information.
    /// </returns>
    [HttpPost("access-keys/{id:guid}/revoke")]
    public async Task<ActionResult<AccessKeyDto>> RevokeKeyAsync(Guid id, CancellationToken cancellationToken) =>
        Ok(await accessKeys.RevokeAsync(id, cancellationToken));

    /// <summary>
    /// Replaces an access key while preserving its workspace permissions.
    /// </summary>
    /// <param name="id">
    /// The identifier of the key to replace.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels request processing.
    /// </param>
    /// <returns>
    /// The replacement key information and its newly issued full secret.
    /// </returns>
    [HttpPost("access-keys/{id:guid}/rotate")]
    public async Task<ActionResult<IssuedAccessKeyDto>> RotateKeyAsync(Guid id, CancellationToken cancellationToken) =>
        Ok(await accessKeys.RotateAsync(id, cancellationToken));

    /// <summary>
    /// Updates an access key's workspace grants and permission to create spaces.
    /// </summary>
    /// <param name="id">
    /// The identifier of the key to update.
    /// </param>
    /// <param name="request">
    /// The desired permissions and expected access version for concurrency checking.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels request processing.
    /// </param>
    /// <returns>
    /// The key information with its updated permissions.
    /// </returns>
    [HttpPut("access-keys/{id:guid}/grants")]
    public async Task<ActionResult<AccessKeyDto>> SetGrantsAsync(Guid id, UpdateAccessKeyGrantsRequest request, CancellationToken cancellationToken) =>
        Ok(await accessKeys.SetGrantsAsync(id, request, cancellationToken));

    /// <summary>
    /// Lists the configured model routes for search and conversation capabilities.
    /// </summary>
    /// <param name="cancellationToken">
    /// Cancels request processing.
    /// </param>
    /// <returns>
    /// The model routes and their current configuration.
    /// </returns>
    [HttpGet("inference")]
    public async Task<ActionResult<IReadOnlyList<InferenceRouteDto>>> GetInferenceAsync(CancellationToken cancellationToken) =>
        Ok(await inference.GetAsync(cancellationToken));

    /// <summary>
    /// Saves the model route for a supported capability.
    /// </summary>
    /// <param name="capability">
    /// The capability whose model route is being configured.
    /// </param>
    /// <param name="request">
    /// The provider connection, model and capability-specific settings to save.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels request processing.
    /// </param>
    /// <returns>
    /// The saved model route.
    /// </returns>
    [HttpPut("inference/{capability}")]
    public async Task<ActionResult<InferenceRouteDto>> SaveInferenceAsync(string capability, SaveInferenceRouteRequest request, CancellationToken cancellationToken) =>
        Ok(await inference.SaveAsync(capability, request, cancellationToken));

    /// <summary>
    /// Loads model provider connections and the available provider presets.
    /// </summary>
    /// <param name="cancellationToken">
    /// Cancels request processing.
    /// </param>
    /// <returns>
    /// Provider settings without plaintext credentials.
    /// </returns>
    [HttpGet("inference/providers")]
    public async Task<ActionResult<InferenceProviderSettingsDto>> GetProvidersAsync(CancellationToken cancellationToken) =>
        Ok(await inference.GetProvidersAsync(cancellationToken));

    /// <summary>
    /// Saves a model provider connection and its supported model settings.
    /// </summary>
    /// <param name="request">
    /// The provider identity, connection details, credentials and model settings to save.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels request processing.
    /// </param>
    /// <returns>
    /// The refreshed provider settings without plaintext credentials.
    /// </returns>
    [HttpPut("inference/providers")]
    public async Task<ActionResult<InferenceProviderSettingsDto>> SaveProviderAsync(SaveInferenceProviderRequest request, CancellationToken cancellationToken) =>
        Ok(await inference.SaveProviderAsync(request, cancellationToken));
}
