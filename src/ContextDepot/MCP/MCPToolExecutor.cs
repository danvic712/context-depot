using ContextDepot.Application.ActivityRecords;

namespace ContextDepot.MCP;

/// <summary>Executes MCP tool handlers with consistent error classification, localization and activity capture access.</summary>
/// <param name="httpContextAccessor">Provides the current HTTP request context.</param>
public sealed class MCPToolExecutor(IHttpContextAccessor httpContextAccessor)
{
    internal ActivityCallCapture? ActivityCapture => httpContextAccessor.HttpContext?.RequestServices
        .GetService<MCPActivityFilter>()?.Active;

    /// <summary>Runs a value-returning MCP tool operation and translates domain exceptions.</summary>
    /// <typeparam name="T">The tool result type.</typeparam>
    /// <param name="operation">The tool operation to execute.</param>
    /// <param name="logger">The tool logger.</param>
    /// <returns>The tool result.</returns>
    public async Task<T> ExecuteAsync<T>(Func<Task<T>> operation, ILogger logger)
    {
        try
        {
            return await operation();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            ClassifyFailure(exception);
            MCPToolErrorMapper.Throw(exception, logger, GetRequestLocale());
            throw;
        }
    }

    /// <summary>Runs a void MCP tool operation and translates domain exceptions.</summary>
    /// <param name="operation">The tool operation to execute.</param>
    /// <param name="logger">The tool logger.</param>
    /// <returns>A task representing the tool execution.</returns>
    public async Task ExecuteAsync(Func<Task> operation, ILogger logger)
    {
        try
        {
            await operation();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            ClassifyFailure(exception);
            MCPToolErrorMapper.Throw(exception, logger, GetRequestLocale());
            throw;
        }
    }

    private void ClassifyFailure(Exception exception)
    {
        if (ActivityCapture is { } capture)
            capture.ErrorCategory = ActivityErrorCategory.FromException(exception);
    }

    /// <summary>Extracts the primary request locale tag from the HTTP Accept-Language header.</summary>
    /// <returns>The primary locale tag, or <see langword="null"/> when absent.</returns>
    public string? GetRequestLocale()
    {
        var acceptedLanguages = httpContextAccessor.HttpContext?.Request.Headers.AcceptLanguage.ToString();
        return acceptedLanguages?.Split(',', 2)[0].Split(';', 2)[0].Trim();
    }
}
