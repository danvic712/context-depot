namespace ContextDepot.Application.AgentSessions.Dtos;

/// <summary>Receipt only; accepted does not imply extraction or a Context write.</summary>
public sealed record SessionCaptureReceipt(string Status, Guid? ReceiptId = null,
    Guid? TurnReceiptId = null, string? ResultCode = null)
{
    /// <summary>Optional, unconfirmed directory association for an authenticated host only.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ProjectSuggestion? ProjectSuggestion { get; init; }

    /// <summary>Original retention deadline for the local activity link, including idempotent retries.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public DateTimeOffset? LinkUntil { get; init; }

    /// <summary>Internal notification for a newly paired turn only.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool BecameReady { get; init; }
}
