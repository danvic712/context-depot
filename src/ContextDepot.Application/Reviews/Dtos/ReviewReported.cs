using System.ComponentModel;

namespace ContextDepot.Application.Reviews.Dtos;

/// <summary>Trusted management contract for reported data. Identifiers are scoped to the authorized workspace.</summary>
public sealed record ReviewReported(
    [property: Description("Identifier for the issue or target described here.")]
    Guid Id,
    [property: Description("Effective state. The closed filter includes resolved, dismissed and obsolete.")]
    string Status,
    [property: Description("False if the same issue was already recorded.")]
    bool Created);
