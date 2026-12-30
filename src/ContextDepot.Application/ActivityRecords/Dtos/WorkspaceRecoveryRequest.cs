using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Inspect a waiting turn or act on a previously inspected revision.</summary>
public sealed record WorkspaceRecoveryRequest(
    [property: Description("Protected, short-lived turn reference.")] string TurnRef,
    [property: Description("inspect, assign, retry or ignore.")] string Action,
    [property: Description("Confirmation issued for the inspected revision.")] string? Confirmation = null,
    [property: Description("Unique operation ID reused only for retries.")] Guid? RequestId = null,
    [property: Description("Authorized existing target for assign only.")] Guid? WorkspaceId = null);
