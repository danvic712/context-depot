using ContextDepot.Infrastructure.Access;

namespace ContextDepot.Middlewares;

/// <summary>Grants internal workspace access to trusted web API endpoints and enforces management guards on mutating routes.</summary>
/// <param name="next">The next middleware in the pipeline.</param>
public sealed class WebWorkspaceAccessMiddleware(RequestDelegate next)
{
    /// <summary>Applies web management checks and enables internal workspace access for web API requests.</summary>
    /// <param name="context">The current HTTP context.</param>
    /// <param name="access">The request-scoped workspace access context.</param>
    /// <returns>A task representing middleware completion.</returns>
    public async Task InvokeAsync(HttpContext context, WorkspaceAccessContext access)
    {
        if (context.Request.Path.StartsWithSegments("/api/activity") ||
            context.Request.Path.StartsWithSegments("/api/agent-calls") &&
            context.Request.Path.Value!.TrimEnd('/').EndsWith("/capture", StringComparison.OrdinalIgnoreCase))
        {
            WebManagementRequestGuard.RequireManagementRequest(context);
            access.AllowInternalAccess();
            await next(context);
            return;
        }

        if (!context.Request.Path.StartsWithSegments("/api/workspaces") &&
            !context.Request.Path.StartsWithSegments("/api/knowledge") &&
            !context.Request.Path.StartsWithSegments("/api/agent-calls") &&
            !context.Request.Path.StartsWithSegments("/api/documents") &&
            !context.Request.Path.StartsWithSegments("/api/contexts") &&
            !context.Request.Path.StartsWithSegments("/api/settings"))
        {
            await next(context);
            return;
        }

        if (context.Request.Path.StartsWithSegments("/api/settings") ||
            context.Request.Path.StartsWithSegments("/api/documents") || context.Request.Path.StartsWithSegments("/api/contexts"))
            WebManagementRequestGuard.RequireManagementRequest(context);

        // Appearance is a deployment default.
        if (context.Request.Path.StartsWithSegments("/api/settings/appearance"))
        {
            await next(context);
            return;
        }

        access.AllowInternalAccess();
        await next(context);
    }
}
