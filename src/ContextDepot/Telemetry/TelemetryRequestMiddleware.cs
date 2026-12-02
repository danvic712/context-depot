using ContextDepot.Infrastructure.Telemetry;

namespace ContextDepot.Telemetry;

internal sealed class TelemetryRequestMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, TelemetryRuntimeState runtime, TelemetryMetricCollection metrics, TimeProvider clock)
    {
        var entered = runtime.Capture();
        var started = entered.SendsMetrics ? clock.GetTimestamp() : 0;
        try
        {
            await next(context);
        }
        finally
        {
            var operation = AspNetCoreTelemetry.RecordOperation(context);
            if (entered.SendsMetrics) metrics.RecordRequest(entered.Epoch, clock.GetElapsedTime(started).TotalSeconds, operation);
        }
    }
}
