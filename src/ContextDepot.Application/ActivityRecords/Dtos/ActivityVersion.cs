using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>The version attribution of a Markdown document returned by a tool.</summary>
/// <param name="Kind">Either known or unknown.</param>
/// <param name="ContentHash">The lowercase SHA-256 hash for a known version, or null.</param>
public sealed record ActivityVersion(
    [property: Description("Either known or unknown.")] string Kind,
    [property: Description("The lowercase SHA-256 hash for a known version, or null.")] string? ContentHash);
