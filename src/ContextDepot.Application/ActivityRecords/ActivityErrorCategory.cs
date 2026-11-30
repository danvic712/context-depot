using ContextDepot.Domain.ActivityRecords;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Domain.Exceptions;

namespace ContextDepot.Application.ActivityRecords;

/// <summary>Maps known business failures to the allowlisted activity categories.</summary>
public static class ActivityErrorCategory
{
    /// <summary>Classifies a failure by exception type and stable business code, not message text.</summary>
    public static ActivityFailureCategory FromException(Exception exception) => exception switch
    {
        ContextDepotBusinessException business => business.ErrorCode switch
        {
            ApplicationErrorCodes.WorkspaceUnavailable or ApplicationErrorCodes.Unauthorized => ActivityFailureCategory.WorkspaceDenied,
            ApplicationErrorCodes.ContextNotFound or ApplicationErrorCodes.DocumentNotFound or
                ApplicationErrorCodes.WorkspaceNotFound or ApplicationErrorCodes.WorkspaceParentNotFound => ActivityFailureCategory.NotFound,
            ApplicationErrorCodes.ContextConcurrencyConflict or ApplicationErrorCodes.ContextKindConflict or
                ApplicationErrorCodes.WorkspaceConcurrencyConflict or ApplicationErrorCodes.WorkspacePathConflict or
                ApplicationErrorCodes.DocumentConflict or ApplicationErrorCodes.SessionConflict or
                ApplicationErrorCodes.SessionCaptureConflict or ApplicationErrorCodes.SessionClosed => ActivityFailureCategory.Conflict,
            ApplicationErrorCodes.InvalidRequest or ApplicationErrorCodes.InvalidSearchQuery or
                ApplicationErrorCodes.InvalidContextKind or ApplicationErrorCodes.InvalidContextContent or
                ApplicationErrorCodes.InvalidContextKey or ApplicationErrorCodes.InvalidContextMetadata or
                ApplicationErrorCodes.InvalidContextQuality or ApplicationErrorCodes.InvalidContextValidity or
                ApplicationErrorCodes.InvalidVerificationStatus or ApplicationErrorCodes.InvalidSupersedeTarget or
                ApplicationErrorCodes.InvalidWorkspacePath or ApplicationErrorCodes.InvalidWorkspaceName or
                ApplicationErrorCodes.InvalidWorkspaceSubject or ApplicationErrorCodes.InvalidWorkspaceMetadata or
                ApplicationErrorCodes.InvalidDocumentTitle or ApplicationErrorCodes.InvalidDocumentPath or
                ApplicationErrorCodes.InvalidDocumentLinks or ApplicationErrorCodes.InvalidSessionCapture or
                ApplicationErrorCodes.ContextBudgetInvalid => ActivityFailureCategory.InvalidArgument,
            _ => ActivityFailureCategory.ToolError
        },
        ArgumentException or System.Text.Json.JsonException => ActivityFailureCategory.InvalidArgument,
        _ => ActivityFailureCategory.ToolError
    };
}
