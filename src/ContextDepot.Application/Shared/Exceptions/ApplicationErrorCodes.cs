using ContextDepot.Domain.Exceptions;

namespace ContextDepot.Application.Shared.Exceptions;

public static class ApplicationErrorCodes
{
    /// <summary>
    /// Identifies a permanent context deletion rejected because the observed revision is no longer current.
    /// </summary>
    public const string KnowledgeDeleteConflict = "KnowledgeDeleteConflict";
    /// <summary>The destination is occupied or the source changed.</summary>
    public const string KnowledgeMoveConflict = "KnowledgeMoveConflict";
    /// <summary>The source changed. Refresh the reader.</summary>
    public const string KnowledgeMoveSourceChanged = "KnowledgeMoveSourceChanged";
    /// <summary>The Markdown file and its index differ. Synchronize the source first.</summary>
    public const string KnowledgeMoveSourceOutOfSync = "KnowledgeMoveSourceOutOfSync";
    /// <summary>The destination path is occupied.</summary>
    public const string KnowledgeMoveDestinationOccupied = "KnowledgeMoveDestinationOccupied";
    /// <summary>The destination contains a duplicate or the same key.</summary>
    public const string KnowledgeMoveDuplicate = "KnowledgeMoveDuplicate";
    /// <summary>The document is isolated pending transfer recovery.</summary>
    public const string KnowledgeMoveRecoveryPending = "KnowledgeMoveRecoveryPending";

    public const string SetupConflict = "SetupConflict";
    public const string SetupRequired = "SetupRequired";
    public const string SetupIncomplete = "SetupIncomplete";
    public const string SetupUnavailable = "SetupUnavailable";
    public const string InvalidSetupWorkspace = "InvalidSetupWorkspace";
    public const string InvalidSetupStep = "InvalidSetupStep";
    public const string SettingsForbidden = "SettingsForbidden";
    public const string AccessKeyNotFound = "AccessKeyNotFound";
    public const string SettingsConflict = "SettingsConflict";
    public const string InvalidInferenceConfiguration = "InvalidInferenceConfiguration";
    public const string InvalidRequest = "InvalidRequest";
    public const string Unauthorized = "Unauthorized";
    public const string WorkspacePathConflict = "workspace.path_conflict";
    public const string DataProtectionKeyRingInvalid = "DataProtectionKeyRingInvalid";
    public const string RetrievalConfigurationInvalid = "RetrievalConfigurationInvalid";
    public const string IndexRepairConfigurationInvalid = "IndexRepairConfigurationInvalid";
    public const string InvalidAppearanceTheme = "InvalidAppearanceTheme";
    public const string InvalidAppearanceLanguage = "InvalidAppearanceLanguage";
    public const string AgentCallNotFound = "agentCallNotFound";
    public const string InvalidResourceQuery = "InvalidResourceQuery";
    public const string InternalError = "InternalError";
    public const string ContextNotFound = "ContextNotFound";
    public const string ContextConcurrencyConflict = "ContextConcurrencyConflict";
    public const string ContextWriteFailed = "ContextWriteFailed";
    public const string ContextKindConflict = "ContextKindConflict";
    public const string InvalidContextContent = "InvalidContextContent";
    public const string InvalidContextKind = "InvalidContextKind";
    public const string InvalidContextKey = "InvalidContextKey";
    public const string InvalidContextMetadata = "InvalidContextMetadata";
    public const string InvalidContextQuality = DomainErrorCodes.InvalidContextQuality;
    public const string InvalidContextValidity = DomainErrorCodes.InvalidContextValidity;
    public const string InvalidStateKey = "InvalidStateKey";
    public const string InvalidSupersedeTarget = "InvalidSupersedeTarget";
    public const string InvalidVerificationStatus = "InvalidVerificationStatus";
    public const string SecretContentRejected = "SecretContentRejected";
    public const string ContextTooLarge = "ContextTooLarge";
    public const string WorkspaceNotFound = "WorkspaceNotFound";
    public const string WorkspaceUnavailable = "WorkspaceUnavailable";
    public const string InvalidWorkspaceSubject = "InvalidWorkspaceSubject";
    public const string WorkspaceParentNotFound = "WorkspaceParentNotFound";
    public const string WorkspaceConcurrencyConflict = "WorkspaceConcurrencyConflict";
    public const string WorkspaceWriteFailed = "WorkspaceWriteFailed";
    public const string InvalidWorkspaceName = "InvalidWorkspaceName";
    public const string InvalidWorkspaceMetadata = "InvalidWorkspaceMetadata";
    public const string InvalidWorkspacePath = "InvalidWorkspacePath";
    public const string DocumentNotFound = "DocumentNotFound";
    public const string DocumentConflict = "DocumentConflict";
    public const string InvalidDocumentTitle = "InvalidDocumentTitle";
    public const string InvalidDocumentPath = "InvalidDocumentPath";
    public const string InvalidDocumentLinks = "InvalidDocumentLinks";
    public const string DocumentWriteFailed = "DocumentWriteFailed";
    /// <summary>
    /// Identifies a permanent document deletion that failed while accessing canonical Markdown.
    /// </summary>
    public const string DocumentDeleteFailed = "DocumentDeleteFailed";
    public const string ContextBudgetInvalid = "ContextBudgetInvalid";
    public const string DatabaseMigrationFailed = "DatabaseMigrationFailed";
    public const string DatabaseUnavailable = "DatabaseUnavailable";
    public const string DesignTimeConfigurationMissing = "DesignTimeConfigurationMissing";
    public const string MarkdownRootUnavailable = "MarkdownRootUnavailable";
    public const string EmbeddingConfigurationInvalid = "EmbeddingConfigurationInvalid";
    public const string EmbeddingGeneratorUnavailable = "EmbeddingGeneratorUnavailable";
    public const string EmbeddingGeneratorInvalidResponse = "EmbeddingGeneratorInvalidResponse";
    public const string EmbeddingDimensionMismatch = "EmbeddingDimensionMismatch";
    public const string MarkdownFileMissing = "MarkdownFileMissing";
    public const string IndexRepairRequestInvalid = "IndexRepairRequestInvalid";
    public const string VectorSearchFailed = "VectorSearchFailed";
    public const string ContextCreateOnlyCapacity = "ContextCreateOnlyCapacity";
    public const string SessionUnavailable = "SessionUnavailable";
    public const string SessionClosed = "SessionClosed";
    public const string SessionConflict = "SessionConflict";
    public const string InvalidSessionCapture = "InvalidSessionCapture";
    public const string SessionCaptureConflict = "SessionCaptureConflict";
    public const string SessionCaptureCapacity = "SessionCaptureCapacity";
    public const string SessionCaptureUnavailable = "SessionCaptureUnavailable";
    public const string SessionCaptureLeaseLost = "SessionCaptureLeaseLost";
    public const string InvalidSearchQuery = "InvalidSearchQuery";
}
