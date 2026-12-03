using System.Diagnostics;
using ContextDepot.Infrastructure.Telemetry;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http.Features;
using OpenTelemetry;

namespace ContextDepot.Telemetry;

internal sealed class AspNetCoreTelemetry(TelemetryRuntimeState runtime, OtlpDispatcher output) : BaseProcessor<Activity>
{
    private const string SourceName = "Microsoft.AspNetCore";
    private const string EpochProperty = "ContextDepot.ServerTraceEpoch";
    private const string OperationProperty = "ContextDepot.ServerOperation";
    private const string ErrorProperty = "ContextDepot.ServerError";

    public override void OnStart(Activity activity)
    {
        if (activity.Kind == ActivityKind.Server && activity.Source.Name == SourceName && runtime.Capture() is { SendsTraces: true } entered)
            activity.SetCustomProperty(EpochProperty, entered.Epoch);
    }

    public override void OnEnd(Activity activity)
    {
        if (activity.GetCustomProperty(EpochProperty) is not long epoch || activity.IdFormat != ActivityIdFormat.W3C) return;
        if (!runtime.WithCurrent(value => new ExportFence(epoch).Matches(value))) return;
        activity.SetCustomProperty(ErrorProperty, activity.Status == ActivityStatusCode.Error);
        if (PrepareForExport(activity)) output.RecordServerSpan(activity, epoch);
        else output.RecordServerProjectionFailure(epoch);
    }

    public static bool PrepareForExport(Activity activity)
    {
        // There is no public API to remove events, links, or instrumentation scope attributes.
        // Do not send a native server Activity carrying any of those unapproved fields.
        if (activity.Events.Any() || activity.Links.Any() || activity.Source.Tags?.Any() == true) return false;
        foreach (var tag in activity.TagObjects.ToArray()) activity.SetTag(tag.Key, null);
        activity.TraceStateString = null;
        var operation = activity.GetCustomProperty(OperationProperty) as ServerOperation;
        var method = operation?.Method ?? "_OTHER";
        var route = operation?.Route;
        activity.DisplayName = route is null ? method : $"{method} {route}";
        activity.SetTag("http.request.method", method);
        if (route is not null) activity.SetTag("http.route", route);
        if (operation?.StatusCode is >= 100 and <= 599) activity.SetTag("http.response.status_code", operation.StatusCode);
        activity.SetStatus(activity.GetCustomProperty(ErrorProperty) is true || operation?.StatusCode >= 500
            ? ActivityStatusCode.Error : ActivityStatusCode.Unset);
        return true;
    }

    public static ServerOperation RecordOperation(HttpContext context)
    {
        // Endpoint templates are server metadata. Never fall back to the request URL.
        var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ??
            (context.Features.Get<IExceptionHandlerFeature>()?.Endpoint as RouteEndpoint)?.RoutePattern.RawText;
        var method = context.Request.Method switch
        {
            "GET" or "HEAD" or "POST" or "PUT" or "DELETE" or "CONNECT" or "OPTIONS" or "TRACE" or "PATCH" or "QUERY" => context.Request.Method,
            _ => "_OTHER"
        };
        var operation = new ServerOperation(method, route is { Length: <= 256 } ? route : null, context.Response.StatusCode);
        context.Features.Get<IHttpActivityFeature>()?.Activity.SetCustomProperty(OperationProperty, operation);
        return operation;
    }

    public sealed record ServerOperation(string Method, string? Route, int StatusCode);
}
