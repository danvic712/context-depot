using ContextDepot.Application.Shared.Exceptions;
using Microsoft.AspNetCore.Mvc;

namespace ContextDepot.Extensions;

/// <summary>Registers host error handling and SPA fallback routing.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers ProblemDetails, the global exception handler and model-state error translation.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddContextDepotErrorHandling(this IServiceCollection services)
    {
        services.AddProblemDetails();
        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.Configure<ApiBehaviorOptions>(options =>
        {
            options.InvalidModelStateResponseFactory = context =>
                throw new ContextDepotApplicationException(ApplicationErrorCodes.InvalidRequest,
                    context.ModelState.Where(pair => pair.Value?.Errors.Count > 0)
                        .ToDictionary(pair => pair.Key, _ => new[] { ApplicationErrorCodes.InvalidRequest }));
        });
        return services;
    }

    /// <summary>Maps the SPA fallback endpoint while preserving 404 responses for server paths.</summary>
    /// <param name="endpoints">The endpoint route builder.</param>
    /// <returns>The fallback endpoint convention builder.</returns>
    public static IEndpointConventionBuilder MapContextDepot(
        this IEndpointRouteBuilder endpoints)
    {
        var fallback = endpoints.MapFallbackToFile("index.html");
        fallback.Add(endpoint =>
        {
            var serveIndex = endpoint.RequestDelegate!;
            endpoint.RequestDelegate = context => IsServerPath(context.Request.Path)
                ? Results.NotFound().ExecuteAsync(context)
                : serveIndex(context);
        });
        return fallback;
    }

    private static bool IsServerPath(PathString path) =>
        path.StartsWithSegments("/api") ||
        path.StartsWithSegments("/mcp") ||
        path.StartsWithSegments("/healthz") ||
        path.StartsWithSegments("/readyz");
}
