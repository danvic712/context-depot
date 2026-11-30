using System.Text.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ContextDepot.Extensions;

/// <summary>Formats health check reports as JSON for the readiness endpoint.</summary>
public static class ReadinessResponseWriter
{
    /// <summary>Writes the health report payload to the HTTP response.</summary>
    /// <param name="context">The current HTTP context.</param>
    /// <param name="report">The evaluated health report.</param>
    /// <returns>A task that completes when the response has been written.</returns>
    public static async Task WriteAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json";
        var payload = new
        {
            status = report.Status.ToString().ToLowerInvariant(),
            entries = report.Entries.ToDictionary(
                entry => entry.Key,
                entry => new
                {
                    status = entry.Value.Status.ToString().ToLowerInvariant(),
                    entry.Value.Description,
                    data = entry.Value.Data.ToDictionary(item => item.Key, item => item.Value)
                })
        };
        await JsonSerializer.SerializeAsync(context.Response.Body, payload);
    }
}
