using ContextDepot.Application.Settings.Dtos;
using ContextDepot.Application.Setup.Contracts;
using ContextDepot.Application.Setup.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace ContextDepot.Controllers;

/// <summary>Manages initial installation setup and setup-time inference inspection.</summary>
/// <param name="setup">The installation setup application service.</param>
[ApiController]
[Route("api/setup")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SetupController(ISetupAppService setup) : ControllerBase
{
    /// <summary>Gets the current installation setup status.</summary>
    /// <param name="cancellationToken">Cancels request processing.</param>
    /// <returns>The installation setup status.</returns>
    [HttpGet]
    public async Task<ActionResult<SetupStatusDto>> GetAsync(CancellationToken cancellationToken) =>
        Ok(await setup.GetAsync(cancellationToken));

    /// <summary>Gets the inference provider and route settings available during setup.</summary>
    /// <param name="cancellationToken">Cancels request processing.</param>
    /// <returns>The inference provider and route configuration.</returns>
    [HttpGet("inference")]
    public async Task<ActionResult<InferenceProviderSettingsDto>> GetInferenceAsync(CancellationToken cancellationToken) =>
        Ok(await setup.GetInferenceSettingsAsync(cancellationToken));

    /// <summary>Completes initial installation setup.</summary>
    /// <param name="request">The setup completion parameters.</param>
    /// <param name="cancellationToken">Cancels request processing.</param>
    /// <returns>The setup completion result and any issued access key.</returns>
    [HttpPost("complete")]
    public async Task<ActionResult<SetupCompletionDto>> CompleteAsync(CompleteSetupRequest request, CancellationToken cancellationToken) =>
        Ok(await setup.CompleteAsync(request, cancellationToken));
}
