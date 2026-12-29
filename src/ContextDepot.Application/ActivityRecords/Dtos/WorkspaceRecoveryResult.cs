using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Visible choices or the receipt for one recovery operation.</summary>
public sealed record WorkspaceRecoveryResult(
    [property: Description("waiting, accepted, ignored or unchanged.")] string Status,
    [property: Description("Opaque operation reference.")] string? Confirmation = null,
    [property: Description("Last UTC confirmation deadline.")] DateTimeOffset? Until = null,
    [property: Description("Authorized existing workspace paths keyed by ID.")] Dictionary<Guid, string>? Choices = null,
    [property: Description("Whether new project metadata permits another routing attempt.")] bool CanRetry = false,
    [property: Description("Multiple project candidates were found.")] bool Ambiguous = false,
    [property: Description("Public reason for an unresolved target.")] string? Reason = null,
    [property: Description("UTC expiration of the shorter-lived management ticket.")] DateTimeOffset? TicketUntil = null,
    [property: Description("Server UTC reference time for the confirmation ticket.")] DateTimeOffset? AsOf = null,
    [property: Description("Optional temporary user topic fragments for an authorized inspection only.")] string? Topic = null,
    [property: Description("Unique authorized project name, path or alias match. Never a binding.")] Guid? SuggestedWorkspaceId = null);
