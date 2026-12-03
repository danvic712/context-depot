using System.ComponentModel;

namespace ContextDepot.Application.Settings.Dtos;

/// <summary>The persistent activity collection setting.</summary>
/// <param name="CollectionEnabled">Whether new calls should be observed.</param>
/// <param name="IncludeKnowledgeDetails">Whether trace export may include bounded knowledge details.</param>
/// <param name="UpdatedAt">The UTC time of the last change, or <see langword="null"/> before the first change.</param>
public sealed record ActivityCollectionSettings(
    [property: Description("Whether new calls should be observed.")] bool CollectionEnabled,
    [property: Description("Whether trace export may include bounded knowledge details.")] bool IncludeKnowledgeDetails,
    [property: Description("The UTC time of the last change, or null before the first change.")] DateTimeOffset? UpdatedAt);
