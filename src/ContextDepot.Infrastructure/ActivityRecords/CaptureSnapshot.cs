using ContextDepot.Application.ActivityRecords.Dtos;
namespace ContextDepot.Infrastructure.ActivityRecords;

/// <summary>Only this allowlist survives completion. Scope is checked again on every read.</summary>
internal sealed record CaptureSnapshot(int Version, string Scope, Guid? WorkspaceId, CaptureConclusion Result);
