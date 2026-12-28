using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Discovery receipt or authorized review destination.</summary>
/// <param name="Outcome">Discovery or navigation result: created, linked or resolved.</param>
/// <param name="IssueId">Authorized destination identifier returned only by navigation.</param>
/// <param name="Review">Current authorized review after confirmation.</param>
public sealed record CaptureReviewResponse(
    [property: Description("Discovery or navigation result: created, linked or resolved.")] string Outcome,
    [property: Description("Authorized destination identifier returned only by navigation.")] Guid? IssueId = null,
    [property: Description("Current authorized review after confirmation.")] CaptureReview? Review = null);
