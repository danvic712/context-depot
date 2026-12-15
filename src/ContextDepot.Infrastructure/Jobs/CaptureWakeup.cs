using System.Threading.Channels;
using ContextDepot.Application.AgentSessions.Contracts;
using ContextDepot.Infrastructure.AgentSessions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextDepot.Infrastructure.Jobs;

/// <summary>A single pending notification survives work already in progress. Scheduled maintenance remains independent.</summary>
public sealed class CaptureWakeup(SessionCaptureCycleRunner runner, ILogger<CaptureWakeup> logger)
    : BackgroundService, ICaptureWakeup
{
    private readonly Channel<bool> signals = Channel.CreateBounded<bool>(1);

    /// <inheritdoc />
    public void Signal() => signals.Writer.TryWrite(true);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var _ in signals.Reader.ReadAllAsync(stoppingToken))
        {
            try { await runner.WakeAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception) { logger.LogWarning("Capture wakeup failed. Scheduled maintenance will retry."); }
        }
    }
}
