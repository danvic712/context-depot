using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.Settings.Dtos;
using ContextDepot.Domain.Access;
using ContextDepot.Domain.Workspaces;
using ContextDepot.Domain.AgentSessions;
using Microsoft.EntityFrameworkCore;

namespace ContextDepot.Infrastructure.Repositories;

/// <summary>Aggregate bounded slot signatures in PostgreSQL. No target identities leave the database.</summary>
internal sealed record CaptureOutcomeGroup(string State, string Slots, long Count)
{
    internal static IQueryable<CaptureOutcomeGroup> Query(ContextDepotDbContext db, SessionCaptureOptions settings, DateTimeOffset now)
    {
        return GroupVisible(db.SessionCaptureEvents, db.AccessKeys, db.WorkspaceAccessGrants, db.Database.SqlQuery<CaptureSlotSignature>(Signatures), settings, now);
    }

    internal static FormattableString Signatures =>
        // The unique turn/phase index guarantees one assistant per user. Guard all JSON operations
        // even for legacy data. An invalid element invalidates the entire signature.
        $"""
            SELECT id AS "Id", CASE WHEN jsonb_typeof(candidate_outcomes_json) = 'array' THEN
              CASE WHEN jsonb_array_length(candidate_outcomes_json) BETWEEN 1 AND 3 THEN (
                SELECT CASE WHEN count(DISTINCT slot->'index') = count(*) AND
                    bool_and(coalesce(jsonb_typeof(slot->'index') = 'number'
                      AND slot->>'index' IN ('0','1','2')
                      AND slot->>'index' < jsonb_array_length(candidate_outcomes_json)::text, false))
                  THEN string_agg(CASE
                    WHEN slot->>'outcome' = 'created' AND slot->>'reason' IS NULL THEN 'created'
                    WHEN slot->>'outcome' = 'reused' AND slot->>'reason' IS NULL THEN 'reused'
                    WHEN slot->>'outcome' = 'reused' AND slot->>'reason' = {CaptureReason.SameTurn} THEN slot->>'reason'
                    WHEN slot->>'outcome' = 'rejected' AND slot->>'reason' IN
                      ({CaptureReason.InvalidEvidence},{CaptureReason.SemanticMismatch},
                       {CaptureReason.InsufficientSupport},{CaptureReason.SafetyRejected}) THEN slot->>'reason'
                    WHEN slot->>'outcome' = 'skipped' AND slot->>'reason' IN
                      ({CaptureReason.Conflict},{CaptureReason.Supersedes},{CaptureReason.Refinement},
                       {CaptureReason.UncertainRelation},{CaptureReason.RecallIncomplete}) THEN slot->>'reason'
                    ELSE '?' END, ',' ORDER BY slot->>'index')
                  ELSE '?' END FROM jsonb_array_elements(candidate_outcomes_json) AS slot)
              WHEN candidate_outcomes_json = '[]'::jsonb THEN '' ELSE '?' END ELSE '?' END AS "Slots"
            FROM public.session_capture_events WHERE phase = 'user'
            """;

    internal static IQueryable<CaptureOutcomeGroup> GroupVisible(IQueryable<SessionCaptureEvent> events,
        IQueryable<AccessKey> keys, IQueryable<WorkspaceAccessGrant> grants, IQueryable<CaptureSlotSignature> signatures,
        SessionCaptureOptions settings, DateTimeOffset now)
    {
        var start = now.AddHours(-24);
        var terminal = events.Where(e => e.Status == "completed" || e.Status == "failed");
        var visible = from pair in CapturePair.Retained(terminal, settings, now)
                      join signature in signatures on pair.User.Id equals signature.Id
                      let u = pair.User
                      where u.ProcessedAt >= start && u.ProcessedAt < now &&
                          keys.Any(k => k.Id == u.AccessKeyId && k.RevokedAt == null) &&
                          grants.Any(g => g.AccessKeyId == u.AccessKeyId && g.WorkspaceId == u.WorkspaceId)
                      select new
                      {
                          State = u.Status == "failed" || pair.Assistant.Status == "failed" ? "failed" :
                              u.ExtractorVersion != ValidatedExtractionPlan.CurrentVersion &&
                              u.ExtractorVersion != ValidatedExtractionPlan.EvidenceVersion ? "other" :
                              u.ResultCode == "skipped_no_new_memory" && u.ExtractionReason == "no_durable_knowledge" ? "empty" :
                              u.ExtractionReason != null ? "other" :
                              u.ResultCode == "saved" ? "saved" : u.ResultCode == "skipped_no_new_memory" ? "none" : "other",
                          signature.Slots
                      };
        return visible.GroupBy(x => new { x.State, x.Slots })
            .Select(g => new CaptureOutcomeGroup(g.Key.State, g.Key.Slots, g.LongCount()));
    }

    internal static CaptureOutcomeSnapshot Summarize(DateTimeOffset now, IEnumerable<CaptureOutcomeGroup> groups)
    {
        long failed = 0, saved = 0, none = 0, empty = 0, other = 0;
        long reuseOnly = 0, mixed = 0, noneAccepted = 0;
        var counts = new Dictionary<string, long>();
        foreach (var (state, slots, count) in groups)
        {
            if (state == "failed") failed += count;
            else if (state == "empty" && slots.Length == 0) empty += count;
            else if (state is "saved" or "none" && slots.Length > 0 && !slots.Contains('?'))
            {
                var actions = slots.Split(',');
                var firstTarget = Array.FindIndex(actions, x => x is "created" or "reused");
                var firstReuse = Array.IndexOf(actions, CaptureReason.SameTurn);
                if (actions.Contains("created") != (state == "saved") ||
                    firstReuse >= 0 && (firstTarget < 0 || firstTarget > firstReuse))
                {
                    other += count;
                    continue;
                }
                if (state == "saved") saved += count;
                else
                {
                    // Count each validated turn once, regardless of the number of slots.
                    none += count;
                    if (firstTarget < 0) noneAccepted += count;
                    else if (actions.All(x => x is "reused" or CaptureReason.SameTurn)) reuseOnly += count;
                    else mixed += count;
                }
                foreach (var action in actions)
                {
                    var key = action == CaptureReason.SameTurn ? "reused" : action;
                    counts[key] = counts.GetValueOrDefault(key) + count;
                }
            }
            else other += count;
        }
        long N(string key) => counts.GetValueOrDefault(key);
        var rejects = new CaptureRejectionReasons(N(CaptureReason.InvalidEvidence), N(CaptureReason.SemanticMismatch),
            N(CaptureReason.InsufficientSupport), N(CaptureReason.SafetyRejected));
        var skips = new CaptureSkipReasons(N(CaptureReason.Conflict), N(CaptureReason.Supersedes), N(CaptureReason.Refinement),
            N(CaptureReason.UncertainRelation), N(CaptureReason.RecallIncomplete));
        return new(now, true, now.AddHours(-24),
            new(failed + saved + none + empty + other, failed, saved, none, empty, other),
            new(counts.Values.Sum(), N("created"), N("reused"),
                rejects.InvalidEvidence + rejects.SemanticMismatch + rejects.InsufficientSupport + rejects.SafetyRejected,
                skips.Conflict + skips.Supersedes + skips.Refinement + skips.UncertainRelation + skips.RecallIncomplete, rejects, skips),
            new(reuseOnly, mixed, noneAccepted));
    }
}
