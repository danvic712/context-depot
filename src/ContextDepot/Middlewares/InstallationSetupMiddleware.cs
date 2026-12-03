using ContextDepot.Application.Setup.Contracts;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Domain.Setup;

namespace ContextDepot.Middlewares;

/// <summary>Blocks API and MCP endpoints with `SetupRequired` until initial installation setup has completed.</summary>
/// <param name="next">The next middleware in the pipeline.</param>
public sealed class InstallationSetupMiddleware(RequestDelegate next)
{
    private int completed;

    /// <summary>Verifies installation setup state for protected endpoints.</summary>
    /// <param name="context">The current HTTP context.</param>
    /// <param name="setup">The installation setup service.</param>
    /// <returns>A task representing middleware completion.</returns>
    public async Task InvokeAsync(HttpContext context, ISetupAppService setup)
    {
        var path = context.Request.Path;
        if (path.StartsWithSegments("/api/setup"))
        {
            WebManagementRequestGuard.RequireManagementRequest(context);
            await next(context);
            return;
        }

        if (path.StartsWithSegments("/api/settings/appearance") ||
            (!path.StartsWithSegments("/api/settings") && !path.StartsWithSegments("/api/workspaces") &&
             !path.StartsWithSegments("/api/knowledge") && !path.StartsWithSegments("/api/agent-calls") &&
             !path.StartsWithSegments("/mcp")))
        {
            await next(context);
            return;
        }

        // Completion is permanent for this installation, so ordinary requests need no further setup reads.
        if (Volatile.Read(ref completed) == 0)
        {
            var status = await setup.GetAsync(context.RequestAborted);
            if (status.State == InstallationState.Completed)
                Interlocked.Exchange(ref completed, 1);
            else
                throw new ContextDepotApplicationException(ApplicationErrorCodes.SetupRequired);
        }

        await next(context);
    }
}
