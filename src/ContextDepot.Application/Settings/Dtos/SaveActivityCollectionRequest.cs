using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using ContextDepot.Application.Shared.Exceptions;

namespace ContextDepot.Application.Settings.Dtos;

/// <summary>Updates one or both activity settings; an omitted property leaves that setting unchanged.</summary>
public sealed record SaveActivityCollectionRequest : IValidatableObject
{
    /// <summary>Enables or disables local collection for calls entering after the change.</summary>
    [Description("Enables or disables local collection for calls entering after the change.")]
    public bool? CollectionEnabled { get; init; }

    /// <summary>Allows disclosure of bounded knowledge details by a future configured trace exporter.</summary>
    [Description("Allows disclosure of bounded knowledge details by a future configured trace exporter.")]
    public bool? IncludeKnowledgeDetails { get; init; }

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (CollectionEnabled is null && IncludeKnowledgeDetails is null)
            yield return new ValidationResult(ApplicationErrorCodes.InvalidRequest, [nameof(CollectionEnabled), nameof(IncludeKnowledgeDetails)]);
    }
}
