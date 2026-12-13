using System.ComponentModel;

namespace ContextDepot.Application.Reviews.Dtos;

/// <summary>Trusted management contract for option data. Identifiers are scoped to the authorized workspace.</summary>
public sealed record ReviewOption(
    [property: Description("Stable action code.")]
    string Name,
    [property: Description("Whether the server permits this decision on the current snapshot.")]
    bool Enabled,
    [property: Description("Issue category or reason an action cannot be used.")]
    string? Reason);
