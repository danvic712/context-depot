using ContextDepot.Domain.ActivityRecords;
using ContextDepot.Application.ActivityRecords;
using ContextDepot.Application.ActivityRecords.Contracts;
using ContextDepot.Application.ActivityRecords.Dtos;
using System.Diagnostics.Metrics;
using ContextDepot.Application.Settings.Contracts;
using ContextDepot.Application.Shared.Runtime.Contracts;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace ContextDepot.MCP;

internal sealed class MCPActivityFilter(
    IHttpContextAccessor httpContextAccessor,
    IActivityCollectionState collectionState,
    IServiceScopeFactory scopeFactory,
    TimeProvider clock,
    IIdGenerator idGenerator,
    IMeterFactory meterFactory,
    ILogger<MCPActivityFilter> logger)
{
    private readonly AsyncLocal<ActivityCallCapture?> active = new();
    private readonly Counter<long> lostWrites = meterFactory.Create("ContextDepot.ActivityRecords")
        .CreateCounter<long>("contextdepot.activity.lost_writes");
    private readonly Histogram<double> writeDuration = meterFactory.Create("ContextDepot.ActivityRecords")
        .CreateHistogram<double>("contextdepot.activity.write_duration", "ms");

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

        if (!collectionState.CollectionEnabled)
            return await next(context, cancellationToken);

        var header = http.Request.Headers[ActivityCodes.Header];
        var source = header.Count == 1 ? ActivityAgentSource.Normalize(header[0]) : null;
        var capture = new ActivityCallCapture(idGenerator.NewId(), idGenerator);
        var outer = active.Value;
        var startedAt = clock.GetUtcNow();
        var started = clock.GetTimestamp();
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
            var servedAt = clock.GetUtcNow();
            var elapsed = Math.Max(0, (long)clock.GetElapsedTime(started).TotalMilliseconds);
            var writeStarted = clock.GetTimestamp();
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2), clock);
                // Audit persistence must not share the tool's DbContext or cancellation token.
                await using var scope = scopeFactory.CreateAsyncScope();
                var writer = scope.ServiceProvider.GetRequiredService<IActivityRecordWriter>();
                await writer.WriteAsync(new ActivityCall(capture.Id, keyId, source, tool.ProtocolTool.Name, startedAt, elapsed,
                        outcome, outcome == ActivityOutcome.Failed ? capture.ErrorCategory ?? ActivityFailureCategory.ToolError : null),
                    outcome == ActivityOutcome.Succeeded ? capture.GetDeliveries(servedAt) : [], timeout.Token);
            }
            catch (Exception)
            {
                lostWrites.Add(1);
                logger.LogWarning("Activity record was not written for MCP invocation {CallId}", capture.Id);
            }
            finally
            {
                writeDuration.Record(clock.GetElapsedTime(writeStarted).TotalMilliseconds);
            }
        }
    }

    private static bool IsRequestCanceled(HttpContext http, CancellationToken cancellationToken) =>
        cancellationToken.IsCancellationRequested || http.RequestAborted.IsCancellationRequested;
}
