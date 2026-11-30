using System.ComponentModel.DataAnnotations;

namespace ContextDepot.Application.Settings.Dtos;

/// <summary>Updates the global activity collection setting.</summary>
public sealed record SaveActivityCollectionRequest
{
    /// <summary>Explicitly enables or disables collection for calls entering after the change.</summary>
    public required bool CollectionEnabled { get; init; }
}
