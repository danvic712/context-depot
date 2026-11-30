using ContextDepot.Application.Shared.Dtos;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>A persisted transition in collection state.</summary>
public sealed record ActivityCollectionBoundary(bool CollectionEnabled, DateTimeOffset ChangedAt);
