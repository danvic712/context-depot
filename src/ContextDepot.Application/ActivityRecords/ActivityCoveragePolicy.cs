using ContextDepot.Domain.ActivityRecords;
using ContextDepot.Application.ActivityRecords.Dtos;

namespace ContextDepot.Application.ActivityRecords;

internal static class ActivityCoveragePolicy
{
    public static ActivityCoverage Evaluate(ActivityWindow window, ActivityCoverageEvidence evidence)
    {
        var cursor = window.From;
        var end = window.ObservedTo;
        if (cursor >= end)
            return new(ActivityCodes.CoverageUnknown, null, null, [ActivityCodes.UnknownCoverageReason]);

        var enabled = evidence.PriorBoundary?.CollectionEnabled == true;
        var hasBoundary = evidence.PriorBoundary is not null;
        var beforeCollection = false;
        var collectionDisabled = false;
        // Persisted rows prove observation at those instants only, including a delivery finished after disable.
        var first = evidence.FirstObserved < end ? evidence.FirstObserved : null;
        var last = first is not null && evidence.LastObserved is { } observed ? Earlier(observed.AddTicks(1), end) : (DateTimeOffset?)null;
        foreach (var boundary in evidence.Boundaries)
        {
            IncludeInterval(boundary.ChangedAt);
            enabled = boundary.CollectionEnabled;
            hasBoundary = true;
        }
        IncludeInterval(end);

        var reasons = new List<string>();
        if (beforeCollection) reasons.Add(ActivityCodes.BeforeCollection);
        if (collectionDisabled) reasons.Add(ActivityCodes.CollectionDisabled);
        // An enabled setting does not certify continuous observation or successful persistence.
        if (first is null && evidence.FirstObserved is null) return new(ActivityCodes.CoverageDisabled, null, null, reasons);
        reasons.Add(ActivityCodes.UnknownCoverageReason);
        return new(ActivityCodes.CoverageUnknown, first, last, reasons);

        void IncludeInterval(DateTimeOffset until)
        {
            if (until <= cursor) return;
            if (enabled)
            {
                first = first is { } currentFirst ? Earlier(currentFirst, cursor) : cursor;
                last = last is { } currentLast && currentLast > until ? currentLast : until;
            }
            else if (hasBoundary)
            {
                collectionDisabled = true;
            }
            else
            {
                beforeCollection = true;
            }
            cursor = until;
        }
    }

    private static DateTimeOffset Earlier(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;
}
