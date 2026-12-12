namespace ContextDepot.Application.AgentSessions.Dtos;

public sealed record RoutingCandidateSet(IReadOnlyList<RoutingCandidate> Candidates,
    string ResolverVersion = RoutingCandidatePolicy.Version, RouteDecision? Outcome = null);
