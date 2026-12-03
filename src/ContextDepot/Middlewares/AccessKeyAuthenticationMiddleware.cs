using ContextDepot.Infrastructure.Contracts;
using ContextDepot.Infrastructure.Access;
using ContextDepot.Application.Shared.Exceptions;

namespace ContextDepot.Middlewares;

/// <summary>Authenticates `/mcp` requests using the `X-ContextDepot-Key` header and populates the request workspace access context.</summary>
/// <param name="next">The next middleware in the pipeline.</param>
public sealed class AccessKeyAuthenticationMiddleware(RequestDelegate next)
{
    private const string HeaderName = "X-ContextDepot-Key";

    /// <summary>Authenticates MCP requests before invoking downstream middleware.</summary>
    /// <param name="httpContext">The current HTTP context.</param>
    /// <param name="authenticator">The access key authenticator.</param>
    /// <param name="accessContext">The request-scoped workspace access context.</param>
    /// <returns>A task representing middleware completion.</returns>
    public async Task InvokeAsync(
        HttpContext httpContext,
        IAccessKeyAuthenticator authenticator,
        WorkspaceAccessContext accessContext)
    {
        if (!httpContext.Request.Path.StartsWithSegments("/mcp"))
        {
            await next(httpContext);
            return;
        }

        var values = httpContext.Request.Headers[HeaderName];
        if (values.Count != 1 || string.IsNullOrWhiteSpace(values[0]))
        {
            throw new ContextDepotApplicationException(ApplicationErrorCodes.Unauthorized);
        }

        var identity = await authenticator.AuthenticateAsync(values[0]!, httpContext.RequestAborted);
        if (identity is null)
        {
            throw new ContextDepotApplicationException(ApplicationErrorCodes.Unauthorized);
        }

        accessContext.Initialize(identity);
        await next(httpContext);
    }

}
