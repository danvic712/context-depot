namespace ContextDepot.Application.Settings.Dtos;

/// <summary>The persistent activity collection setting.</summary>
/// <param name="CollectionEnabled">Whether new calls should be observed.</param>
/// <param name="UpdatedAt">The UTC time of the last change, or <see langword="null"/> before the first change.</param>
public sealed record ActivityCollectionSettings(bool CollectionEnabled, DateTimeOffset? UpdatedAt);
