using System.Data.Common;
using ContextDepot.Application.Shared.Exceptions;

namespace ContextDepot.Infrastructure.RuntimeConfiguration;

/// <summary>Translate session settings storage failures without hiding caller cancellation.</summary>
internal static class SessionSettingsStorage
{
    internal static async Task<T> ExecuteAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken)
    {
        try
        {
            return await operation();
        }
        catch (Exception ex) when (ex is DbException or TimeoutException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new ContextDepotApplicationException(ApplicationErrorCodes.DatabaseUnavailable);
        }
    }
}
