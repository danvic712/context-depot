using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Confirm one group or resolve an existing review.</summary>
/// <param name="RequestRef">Opaque confirmation reference for the indicated candidate group.</param>
/// <param name="RequestId">Confirmation identifier issued with the request reference.</param>
/// <param name="ReviewRef">Opaque reference for resolving a linked review before expiry.</param>
public sealed record CaptureReviewRequest(
    [property: Description("Opaque confirmation reference for the indicated candidate group.")] string? RequestRef = null,
    [property: Description("Confirmation identifier issued with the request reference.")] Guid? RequestId = null,
    [property: Description("Opaque reference for resolving a linked review before expiry.")] string? ReviewRef = null);
