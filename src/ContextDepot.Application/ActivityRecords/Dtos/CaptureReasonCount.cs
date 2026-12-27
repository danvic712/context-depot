using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Distinct turns affected by one public reason.</summary>
/// <param name="Code">Public reason prefixed with skipped, rejected or turn.</param>
/// <param name="TurnCount">Distinct visible logical turns in this bucket.</param>
public sealed record CaptureReasonCount(
    [property: Description("Public reason prefixed with skipped, rejected or turn.")] string Code,
    [property: Description("Distinct visible logical turns in this bucket.")] int TurnCount);
