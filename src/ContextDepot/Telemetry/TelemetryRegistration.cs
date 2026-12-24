using ContextDepot.Application.Telemetry;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace ContextDepot.Telemetry;

internal static class TelemetryRegistration
{
    private static readonly string MetricServiceInstanceId = Guid.NewGuid().ToString("D");

    public static ResourceBuilder ServiceResource() => ResourceBuilder.CreateEmpty().AddAttributes([
        new("service.name", ContextDepotTelemetryResource.ServiceName), new("service.version", ContextDepotTelemetryResource.ServiceVersion)
    ]);

    /// <summary>Identifies this metric writer independently of its current configuration revision.</summary>
    public static ResourceBuilder MetricResource() => ServiceResource().AddAttributes([
        new("service.instance.id", MetricServiceInstanceId)
    ]);

    public static void AddContextDepotTelemetry(this IServiceCollection services)
    {
        // The OTLP client must not follow redirects or propagate app diagnostics/credentials.
        services.AddHttpClient(OtlpTransport.HttpClientName)
            .RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = false, UseCookies = false, UseProxy = false, ActivityHeadersPropagator = null,
                MaxResponseHeadersLength = 16, MaxResponseDrainSize = 0, PooledConnectionLifetime = TimeSpan.FromMinutes(2)
            });
        services.AddSingleton<OtlpTransport>();
        services.AddSingleton<ProductSpanSource>();
        services.AddSingleton<TelemetryMetricCollection>();
        services.AddScoped<Application.AgentSessions.Contracts.ICaptureMetrics>(sp =>
            sp.GetRequiredService<TelemetryMetricCollection>().CaptureScope());
        services.AddSingleton<OtlpDispatcher>();
        services.AddHostedService(sp => sp.GetRequiredService<TelemetryMetricCollection>());
        services.AddHostedService(sp => sp.GetRequiredService<OtlpDispatcher>());
        services.AddOpenTelemetry().WithTracing(tracing => tracing
            .AddAspNetCoreInstrumentation()
            .SetSampler(new ParentBasedSampler(new AlwaysOnSampler()))
            .AddProcessor(sp => ActivatorUtilities.CreateInstance<AspNetCoreTelemetry>(sp)));
    }
}
