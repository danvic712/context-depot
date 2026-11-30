using ContextDepot.Application.Shared.Exceptions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ContextDepot.Infrastructure.Exceptions;

internal static class ActivityDatabaseFailure
{
    public static async Task<T> ExecuteAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken)
    {
        try
        {
            return await operation();
        }
        catch (Exception error) when (IsUnavailable(error, cancellationToken))
        {
            throw new ContextDepotApplicationException(ApplicationErrorCodes.DatabaseUnavailable);
        }
    }

    public static bool IsUnavailable(Exception error, CancellationToken cancellationToken) =>
        !cancellationToken.IsCancellationRequested && IsConnectionFailure(error);

    private static bool IsConnectionFailure(Exception error) => error switch
    {
        TimeoutException or NpgsqlException { IsTransient: true } or
            PostgresException { SqlState: PostgresErrorCodes.InvalidCatalogName or PostgresErrorCodes.InvalidPassword } => true,
        InvalidOperationException or DbUpdateException when error.InnerException is { } inner => IsConnectionFailure(inner),
        _ => false
    };
}
