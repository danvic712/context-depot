using System.ComponentModel;

namespace ContextDepot.Application.Reviews.Dtos;

/// <summary>Trusted management contract for report data. Identifiers are scoped to the authorized workspace.</summary>
public sealed record ReviewReport(
    [property: Description("Existing knowledge record in the managed workspace.")]
    Guid ContextId,
    [property: Description("Issue category or structured knowledge type for a target.")]
    string Kind,
    [property: Description("Optional second current record in the same workspace.")]
    Guid? RelatedContextId = null);
