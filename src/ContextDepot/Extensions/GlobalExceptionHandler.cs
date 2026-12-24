using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Application.Documents;
using ContextDepot.Domain.Exceptions;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace ContextDepot.Extensions;

/// <summary>Maps domain, application and validation exceptions to RFC 9457 ProblemDetails responses.</summary>
/// <param name="problemDetailsService">The ProblemDetails writer.</param>
/// <param name="logger">The exception logger.</param>
public sealed class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    /// <inheritdoc />
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException)
        {
            return false;
        }

        var businessException = exception as ContextDepotBusinessException;
        var validationException = exception as ValidationException;
        var oversized = exception is BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge };
        var code = oversized ? ApplicationErrorCodes.InvalidRequest : businessException is not null
            ? KnownCode(businessException.ErrorCode, ApplicationErrorCodes.InternalError)
            : validationException is not null
                ? KnownCode(validationException.Errors.FirstOrDefault()?.ErrorCode, ApplicationErrorCodes.InvalidRequest)
                : ApplicationErrorCodes.InternalError;
        var status = oversized ? StatusCodes.Status413PayloadTooLarge : GetStatusCode(code);
        var endpoint = httpContext.Features.Get<IExceptionHandlerFeature>()?.Endpoint;
        if (endpoint?.Metadata.GetMetadata<ResponseCacheAttribute>() is { NoStore: true })
            httpContext.Response.Headers.CacheControl = "no-store";
        var locale = httpContext.Request.Headers.AcceptLanguage.ToString()
            .Split(',', 2)[0].Split(';', 2)[0].Trim();

        if (status == StatusCodes.Status500InternalServerError)
        {
            logger.LogError(exception, "HTTP request failed. TraceId: {TraceId}", httpContext.TraceIdentifier);
        }
        else
        {
            logger.LogWarning("HTTP request failed with error code {ErrorCode}. TraceId: {TraceId}",
                code, httpContext.TraceIdentifier);
        }

        httpContext.Response.StatusCode = status;
        if (status == StatusCodes.Status401Unauthorized)
        {
            httpContext.Response.Headers.WWWAuthenticate = "ContextDepotKey";
        }

        var fieldCodes = businessException?.FieldErrorCodes ?? validationException?.Errors
            .GroupBy(error => error.PropertyName)
            .ToDictionary(group => group.Key, group => group.Select(error =>
                KnownCode(error.ErrorCode, ApplicationErrorCodes.InvalidRequest)).ToArray());
        var problem = CreateProblem(code, status, httpContext.TraceIdentifier, locale);
        if (exception is DocumentLinkValidationException links)
            problem.Extensions["linkErrors"] = links.LinkErrors;
        if (fieldCodes is not null)
        {
            problem.Extensions["errors"] = fieldCodes.ToDictionary(pair => pair.Key,
                pair => pair.Value.Select(errorCode => ApplicationErrorMessages.Get(
                    KnownCode(errorCode, ApplicationErrorCodes.InvalidRequest), locale)).Distinct().ToArray());
        }

        if (await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem
        })) return true;

        await httpContext.Response.WriteAsJsonAsync(problem, options: null,
            contentType: "application/problem+json", cancellationToken: cancellationToken);
        return true;
    }

    /// <summary>Keep management API examples aligned with the localized error envelope.</summary>
    internal static ProblemDetails CreateProblem(string code, int status, string traceId, string? locale) => new()
    {
        Status = status,
        Title = ApplicationErrorMessages.Get(code, locale),
        Extensions = { ["code"] = code, ["traceId"] = traceId }
    };

    private static string KnownCode(string? code, string fallback) =>
        code is not null && ApplicationErrorMessages.Contains(code) ? code : fallback;

    private static int GetStatusCode(string code) => code switch
    {
        ApplicationErrorCodes.SettingsForbidden => StatusCodes.Status403Forbidden,
        ApplicationErrorCodes.AccessKeyNotFound or ApplicationErrorCodes.AgentCallNotFound => StatusCodes.Status404NotFound,
        ApplicationErrorCodes.SettingsConflict or ApplicationErrorCodes.SetupConflict or
            ApplicationErrorCodes.SetupIncomplete => StatusCodes.Status409Conflict,
        ApplicationErrorCodes.Unauthorized => StatusCodes.Status401Unauthorized,
        ApplicationErrorCodes.ContextNotFound or ApplicationErrorCodes.DocumentNotFound or
            ApplicationErrorCodes.WorkspaceNotFound or ApplicationErrorCodes.WorkspaceParentNotFound or
            ApplicationErrorCodes.WorkspaceUnavailable => StatusCodes.Status404NotFound,
        ApplicationErrorCodes.WorkspacePathConflict or ApplicationErrorCodes.WorkspaceConcurrencyConflict or
            ApplicationErrorCodes.ContextConcurrencyConflict or ApplicationErrorCodes.ContextKindConflict or
            ApplicationErrorCodes.DocumentConflict or ApplicationErrorCodes.KnowledgeDeleteConflict or ApplicationErrorCodes.KnowledgeMoveConflict or
            ApplicationErrorCodes.KnowledgeMoveSourceChanged or
            ApplicationErrorCodes.KnowledgeMoveSourceOutOfSync or
            ApplicationErrorCodes.KnowledgeMoveDestinationOccupied or
            ApplicationErrorCodes.KnowledgeMoveDuplicate or
            ApplicationErrorCodes.KnowledgeMoveRecoveryPending => StatusCodes.Status409Conflict,
        ApplicationErrorCodes.SetupRequired or
            ApplicationErrorCodes.SetupUnavailable or ApplicationErrorCodes.DatabaseUnavailable or
            ApplicationErrorCodes.MarkdownRootUnavailable or ApplicationErrorCodes.EmbeddingGeneratorUnavailable => StatusCodes.Status503ServiceUnavailable,
        ApplicationErrorCodes.InternalError or ApplicationErrorCodes.ContextWriteFailed or
            ApplicationErrorCodes.WorkspaceWriteFailed or ApplicationErrorCodes.DocumentWriteFailed or
            ApplicationErrorCodes.DocumentDeleteFailed or
            ApplicationErrorCodes.VectorSearchFailed => StatusCodes.Status500InternalServerError,
        _ => StatusCodes.Status400BadRequest
    };
}
