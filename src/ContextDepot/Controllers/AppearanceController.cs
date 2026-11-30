using ContextDepot.Application.Settings.Contracts;
using ContextDepot.Application.Settings.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace ContextDepot.Controllers;

/// <summary>Reads and updates deployment appearance settings.</summary>
/// <param name="service">The appearance settings application service.</param>
[ApiController]
[Route("api/settings/appearance")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AppearanceController(IAppearanceSettingsAppService service) : ControllerBase
{
    /// <summary>Gets the current theme and language settings.</summary>
    /// <param name="cancellationToken">Cancels request processing.</param>
    /// <returns>The current appearance settings.</returns>
    [HttpGet]
    public async Task<ActionResult<AppearanceSettingsDto>> GetAsync(CancellationToken cancellationToken) =>
        Ok(await service.GetAsync(cancellationToken));

    /// <summary>Updates the deployment theme setting.</summary>
    /// <param name="request">The selected theme.</param>
    /// <param name="cancellationToken">Cancels request processing.</param>
    /// <returns>The saved theme request.</returns>
    [HttpPut("theme")]
    public async Task<ActionResult<ThemeRequest>> SetThemeAsync(
        ThemeRequest request, CancellationToken cancellationToken)
    {
        await service.SetThemeAsync(request, cancellationToken);
        return Ok(request);
    }

    /// <summary>Updates the deployment language setting.</summary>
    /// <param name="request">The selected language.</param>
    /// <param name="cancellationToken">Cancels request processing.</param>
    /// <returns>The saved language request.</returns>
    [HttpPut("language")]
    public async Task<ActionResult<LanguageRequest>> SetLanguageAsync(
        LanguageRequest request, CancellationToken cancellationToken)
    {
        await service.SetLanguageAsync(request, cancellationToken);
        return Ok(request);
    }
}
