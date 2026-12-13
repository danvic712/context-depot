namespace ContextDepot.Infrastructure.Repositories;

/// <summary>Ordered candidate pair returned by the bounded PostgreSQL scan.</summary>
internal sealed record ReviewMatchPair(Guid LeftId, Guid RightId);
