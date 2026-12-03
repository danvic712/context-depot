using System.Reflection;
using ContextDepot.Application.Meta.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace ContextDepot.Controllers;

/// <summary>Exposes build and version metadata for the host.</summary>
[ApiController]
[Route("api/meta")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MetaController : ControllerBase
{
    private static readonly MetaDto Metadata = new(typeof(MetaController).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    /// <summary>Gets the running application version metadata.</summary>
    /// <returns>The application metadata.</returns>
    [HttpGet]
    public ActionResult<MetaDto> Get() => Ok(Metadata);
}
