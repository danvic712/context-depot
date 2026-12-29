using System.Text.RegularExpressions;
using ContextDepot.Application.ActivityRecords;
using ContextDepot.Application.ActivityRecords.Dtos;
using Microsoft.EntityFrameworkCore;

namespace ContextDepot.Infrastructure.ActivityRecords;

/// <summary>Filters deduplicated turns before selecting whole sessions.</summary>
internal static class CaptureQualityQuery
{
    internal static IQueryable<CaptureReadRow> Matches(IQueryable<CaptureReadRow> rows, string? filter, string[] reasons)
    {
        if (filter == CaptureResultFilter.NoCreated)
        {
            var valid = CaptureSessionGroup.Query(rows, filter).Select(g => g.GroupId);
            rows = rows.Where(x => valid.Contains(x.GroupId));
        }
        rows = filter switch
        {
            CaptureResultFilter.HasCreated => rows.Where(x => x.Created > 0),
            CaptureResultFilter.HasReused => rows.Where(x => x.Reused > 0),
            CaptureResultFilter.HasExclusions => rows.Where(x => x.Excluded > 0),
            CaptureResultFilter.Waiting => rows.Where(x => x.Waiting),
            CaptureResultFilter.Failed => rows.Where(x => x.Status == "failed" || x.Status == "incomplete"),
            CaptureResultFilter.Awaiting => rows.Where(x => x.Status == "awaitingWorkspace"),
            CaptureResultFilter.Unmatched => rows.Where(x => x.Status == "noMatch" || x.Status == "ambiguous"),
            CaptureResultFilter.Unknown => rows.Where(x => x.Status == "unknown"),
            _ => rows
        };
        if (reasons.Length == 0) return rows;
        var turns = reasons.Where(x => x.StartsWith("turn.", StringComparison.Ordinal)).Select(x => x[5..]).ToArray();
        var slots = reasons.Where(x => !x.StartsWith("turn.", StringComparison.Ordinal)).Select(x => Regex.Escape(x.Split('.')[1])).ToArray();
        var pattern = "(^|,)(" + string.Join("|", slots) + ")(,|$)";
        var failures = turns.Where(CaptureReadRow.PublicFailure).ToArray();
        return rows.Where(x => (x.Status == "failed" ? failures.Contains(x.Code!) : turns.Contains(x.Status)) ||
            slots.Length > 0 && Regex.IsMatch(x.Slots, pattern));
    }

    internal static IQueryable<CaptureSessionGroup> Groups(IQueryable<CaptureReadRow> rows, string? filter, string[] reasons)
    {
        var groups = CaptureSessionGroup.Query(rows, filter);
        if (reasons.Length == 0) return groups;
        var ids = Matches(rows, filter == CaptureResultFilter.NoCreated ? null : filter, reasons).Select(x => x.GroupId);
        return groups.Where(g => ids.Contains(g.GroupId));
    }

    internal static string[] Reasons(string status, string? code, string slots)
    {
        if (status == "failed" && !CaptureReadRow.PublicFailure(code)) return [];
        var turn = "turn." + (status == "failed" ? code : status);
        if (CaptureQuality.Codes.Contains(turn)) return [turn];
        return slots.Split(',', StringSplitOptions.RemoveEmptyEntries).Distinct()
            .Select(x => CaptureReadRow.Candidate(x, 0)).Where(c => c.Outcome is "skipped" or "rejected")
            .Select(c => c.Outcome + "." + c.Reason).ToArray();
    }

    internal sealed record Totals(int Total, int Sessions, int FailedSessions);
    internal sealed record Bucket(string Status, string? Code, string Slots, int Created, int Reused, int Excluded, int Count);

    internal static IQueryable<Totals> Counts(IQueryable<CaptureReadRow> rows) =>
        rows.GroupBy(x => 1).Select(g => new Totals(g.Count(), g.Select(x => x.GroupId).Distinct().Count(),
            g.Where(x => x.Status == "failed" || x.Status == "incomplete").Select(x => x.GroupId).Distinct().Count()));

    internal static IQueryable<Bucket> Buckets(IQueryable<CaptureReadRow> rows) =>
        rows.GroupBy(x => new { x.Status, x.Slots, x.Created, x.Reused, x.Excluded, Code = x.Status == "failed" ? x.Code : null })
            .Select(g => new Bucket(g.Key.Status, g.Key.Code, g.Key.Slots, g.Key.Created, g.Key.Reused, g.Key.Excluded, g.Count()));

    internal static async Task<CaptureOverview> OverviewAsync(IQueryable<CaptureReadRow> rows, CancellationToken ct) =>
        Summarize(await Counts(rows).SingleOrDefaultAsync(ct), await Buckets(rows).ToArrayAsync(ct));

    internal static CaptureOverview Summarize(Totals? counts, Bucket[] buckets)
    {
        var reasons = buckets.SelectMany(b => Reasons(b.Status, b.Code, b.Slots)
                .Select(code => new CaptureReasonCount(code, b.Count)))
            .GroupBy(r => r.Code).ToDictionary(g => g.Key, g => g.Sum(r => r.TurnCount));
        return new(counts?.Total ?? 0, counts?.Sessions ?? 0,
            new(buckets.Where(b => b.Created > 0).Sum(b => b.Count), buckets.Sum(b => b.Created * b.Count), null),
            new(buckets.Where(b => b.Reused > 0).Sum(b => b.Count), buckets.Sum(b => b.Reused * b.Count), null),
            new(buckets.Where(b => b.Excluded > 0).Sum(b => b.Count), buckets.Sum(b => b.Excluded * b.Count), null),
            new(buckets.Where(b => b.Status is "failed" or "incomplete").Sum(b => b.Count), null, counts?.FailedSessions ?? 0),
            CaptureQuality.Codes.Where(reasons.ContainsKey).OrderByDescending(x => reasons[x])
                .Select(x => new CaptureReasonCount(x, reasons[x])).ToArray());
    }
}
