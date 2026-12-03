using ContextDepot.Application.Shared.Exceptions;

namespace ContextDepot.Middlewares;

// The management header prevents cross-site submissions; management still requires a trusted deployment.
/// <summary>Enforces same-site web management headers on management API endpoints.</summary>
public static class WebManagementRequestGuard
{
    /// <summary>Rejects requests that carry an MCP access key, originate cross-site, or omit the management header on mutations.</summary>
    /// <param name="context">The current HTTP context.</param>
    public static void RequireManagementRequest(HttpContext context)
    {
        if (context.Request.Headers.ContainsKey("X-ContextDepot-Key") ||
            context.Request.Headers["Sec-Fetch-Site"] == "cross-site" ||
            (!HttpMethods.IsGet(context.Request.Method) && context.Request.Headers["X-ContextDepot-Management"] != "web"))
            throw new ContextDepotApplicationException(ApplicationErrorCodes.SettingsForbidden);
    }
}
