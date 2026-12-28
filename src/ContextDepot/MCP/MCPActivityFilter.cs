using ContextDepot.Infrastructure.Telemetry;
using ContextDepot.Telemetry;
using System.Diagnostics;
using ContextDepot.Application.ActivityRecords.Contracts;
using ContextDepot.Application.ActivityRecords.Dtos;
using ContextDepot.Application.ActivityRecords;
using ContextDepot.Application.Shared.Runtime.Contracts;
using ContextDepot.Domain.ActivityRecords;
using ContextDepot.Domain.Telemetry;
using Microsoft.AspNetCore.Http.Features;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using ModelContextProtocol;

namespace ContextDepot.MCP;

internal sealed class MCPActivityFilter(
    IHttpContextAccessor httpContextAccessor,
    IServiceScopeFactory scopeFactory,
    TimeProvider clock,
    ProductSpanSource productSpans,
    TelemetryMetricCollection metrics,
    TelemetryRuntimeState telemetry,
    OtlpDispatcher output,
    ILogger<MCPActivityFilter> logger)
{
    private readonly AsyncLocal<ActivityCallCapture?> active = new();

    public ActivityCallCapture? Active => active.Value;

    public async ValueTask<CallToolResult> InvokeAsync(
        RequestContext<CallToolRequestParams> context,
        McpRequestHandler<CallToolRequestParams, CallToolResult> next,
        CancellationToken cancellationToken)
    {
        var http = httpContextAccessor.HttpContext;
        if (context.MatchedPrimitive is not McpServerTool tool || http is null ||
            !http.Request.Path.StartsWithSegments("/mcp") ||
            http.RequestServices.GetRequiredService<IWorkspaceAccessContext>().AccessKeyId is not { } keyId)
        {
            return await next(context, cancellationToken);
        }

        var entered = telemetry.Capture();
        if (!entered.CollectionEnabled)
            return await next(context, cancellationToken);

        var header = http.Request.Headers[ActivityCodes.Header];
        var source = header.Count == 1 ? ActivityAgentSource.Normalize(header[0]) : null;
        var parent = http.Features.Get<IHttpActivityFeature>()?.Activity;
        var parentContext = parent is { IdFormat: ActivityIdFormat.W3C } ? parent.Context : default;
        var startedAt = clock.GetUtcNow();
        var started = clock.GetTimestamp();
        using var native = entered.SendsTraces ? productSpans.CreateDetached(parentContext, startedAt) : null;
        if (entered.SendsTraces && native is null)
            metrics.RecordDrop(new ExportFence(entered.Epoch, DisclosureEpoch: entered.DisclosureEpoch), "projection");
        var identity = native is null ? SpanIdentity.Create(parentContext) : new SpanIdentity(
            Convert.FromHexString(native.TraceId.ToHexString()), Convert.FromHexString(native.SpanId.ToHexString()));
        var parentSpanId = parentContext.TraceId != default && parentContext.SpanId != default
            ? Convert.FromHexString(parentContext.SpanId.ToHexString()) : null;
        var capture = new ActivityCallCapture();
        var outer = active.Value;
        var outcome = ActivityOutcome.Failed;
        active.Value = capture;
        try
        {
            var result = await next(context, cancellationToken);
            outcome = IsRequestCanceled(http, cancellationToken)
                ? ActivityOutcome.Canceled
                : result.IsError == true ? ActivityOutcome.Failed : ActivityOutcome.Succeeded;
            return result;
        }
        catch (OperationCanceledException) when (IsRequestCanceled(http, cancellationToken))
        {
            outcome = ActivityOutcome.Canceled;
            throw;
        }
        catch (Exception exception)
        {
            capture.ErrorCategory ??= exception is McpProtocolException { ErrorCode: McpErrorCode.InvalidParams }
                ? ActivityFailureCategory.InvalidArgument
                : ActivityErrorCategory.FromException(exception);
            throw;
        }
        finally
        {
            active.Value = outer;
            var completed = clock.GetTimestamp();
            var lost = false;
            try
            {
                var servedAt = clock.GetUtcNow();
                var elapsed = clock.GetElapsedTime(started, completed);
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2), clock);
                // Audit persistence must not share the tool's DbContext or cancellation token.
                await using var scope = scopeFactory.CreateAsyncScope();
                var writer = scope.ServiceProvider.GetRequiredService<IActivityRecordWriter>();
                await writer.WriteAsync(new ActivityCall(identity, parentSpanId, keyId, source, tool.ProtocolTool.Name, startedAt, elapsed,
                        outcome, outcome == ActivityOutcome.Failed ? capture.ErrorCategory ?? ActivityFailureCategory.ToolError : null) { Receipt = capture.Receipt },
                    outcome == ActivityOutcome.Succeeded ? capture.References : [], servedAt, timeout.Token,
                    native is not null ? span => output.RecordProduct(native, span, entered) : null);
            }
            catch (Exception)
            {
                lost = true;
                logger.LogWarning("Activity record was not written for MCP span {TraceId}/{SpanId}", SpanIdentity.Format(identity.TraceId), SpanIdentity.Format(identity.SpanId));
            }
            finally
            {
                if (entered.SendsMetrics) metrics.RecordActivityWrite(entered.Epoch, clock.GetElapsedTime(completed).TotalMilliseconds, lost);
            }
        }
    }

    private static bool IsRequestCanceled(HttpContext http, CancellationToken cancellationToken) =>
        cancellationToken.IsCancellationRequested || http.RequestAborted.IsCancellationRequested;
}
