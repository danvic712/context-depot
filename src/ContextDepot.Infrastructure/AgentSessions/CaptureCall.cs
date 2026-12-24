using System.Diagnostics;
using ContextDepot.Application.AgentSessions.Contracts;
using ContextDepot.Application.AgentSessions.Enums;

namespace ContextDepot.Infrastructure.AgentSessions;

/// <summary>Measure provider invocations separately from reservations, including failed attempts.</summary>
internal static class CaptureCall
{
    internal static async Task<T> RunAsync<T>(ICaptureMetrics? metrics, ProviderCallKind kind, Func<Task<T>> send)
    {
        var started = Stopwatch.GetTimestamp();
        var outcome = "failed";
        try
        {
            var result = await send();
            outcome = "returned";
            return result;
        }
        catch (OperationCanceledException)
        {
            outcome = "cancelled";
            throw;
        }
        finally
        {
            metrics?.Observe(kind.ToString(), outcome, started);
        }
    }
}
