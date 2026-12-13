using System.ComponentModel;

namespace ContextDepot.Application.Reviews.Dtos;

/// <summary>Trusted management contract for candidate data. Identifiers are scoped to the authorized workspace.</summary>
public sealed record ReviewCandidate(
    [property: Description("Zero-based candidate slot within the authorized evidence.")]
    int Index,
    [property: Description("Authorized candidate summary.")]
    string Summary,
    [property: Description("Candidate key, or originating record ID for saved fragments.")]
    string Key,
    [property: Description("Issue category or structured knowledge type for a target.")]
    string Kind,
    [property: Description("Minimal authorized user evidence. Never a complete turn.")]
    string[] Fragments);
