using ContextDepot.Application.AgentSessions;

namespace ContextDepot.Infrastructure.AgentSessions;

/// <summary>Bounds supplemental recall and compares ordered snapshots across index repairs.</summary>
internal sealed record CaptureCoverage(CaptureCoverage.State Status, Guid[] Gaps)
{
    internal enum State { Complete, Partial, Overflow, Stale, Unavailable, Failed }
    internal const int MaxGaps = 5;
    internal bool Usable => Status is State.Complete or State.Partial;

    internal bool Incomplete => Status is State.Overflow or State.Stale or State.Failed;

    internal static CaptureCoverage FromProbe(Guid?[] rows)
    {
        if (rows.Contains(null)) return new(State.Stale, []);
        if (rows.Length > MaxGaps) return new(State.Overflow, []);
        return new(rows.Length == 0 ? State.Complete : State.Partial,
            rows.Select(id => id.GetValueOrDefault()).ToArray());
    }

    internal async Task<bool> MatchesAsync(Func<Task<CaptureCoverage>> probe)
    {
        var next = await probe();
        return next.Status != State.Failed && Status == next.Status && Gaps.SequenceEqual(next.Gaps);
    }

    internal static Guid[]? Merge(IEnumerable<Guid> lanes, Guid[]? gaps)
    {
        var ids = lanes.Union(gaps ?? []).ToArray();
        return ids.Length <= 1 + 3 * CaptureQualityPolicy.Limit ? ids : null;
    }
}
