namespace ContextDepot.Application.Telemetry.Dtos;

/// <summary>Committed exporter settings and the activity policy observed in the same database snapshot.</summary>
/// <param name="Settings">The committed exporter settings.</param>
/// <param name="CollectionEnabled">Whether local activity collection is enabled.</param>
/// <param name="IncludeKnowledgeDetails">Whether product spans may disclose knowledge details.</param>
/// <param name="DisclosureRevision">The persisted revision of the knowledge disclosure policy.</param>
public sealed record TelemetrySettingsCommit(StoredTelemetrySettings Settings, bool CollectionEnabled, bool IncludeKnowledgeDetails,
    long DisclosureRevision);
