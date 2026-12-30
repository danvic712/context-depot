using System.Runtime.CompilerServices;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace ContextDepot.Infrastructure.ActivityRecords;

/// <summary>One row per logical turn, including one-sided hooks. The archiver alone may use an expired anchor.</summary>
internal static class CaptureRows
{
    internal static IQueryable<CaptureReadRow> Query(ContextDepotDbContext db, DateTimeOffset now,
        int retentionHours, CaptureLocator? anchor = null) =>
        Build(db, now, retentionHours, anchor is null ? [] : [anchor], false);

    // Archive by the original protected identity even during a grant change. Web reads always
    // recheck grants against the stored workspace. Never archive an authorization failure.
    internal static IQueryable<CaptureReadRow> Archive(ContextDepotDbContext db, DateTimeOffset now,
        int retentionHours, CaptureLocator[] anchors) => Build(db, now, retentionHours, anchors, true);

    private static IQueryable<CaptureReadRow> Build(ContextDepotDbContext db, DateTimeOffset now,
        int retentionHours, CaptureLocator[] anchors, bool archive)
    {
        if (archive && anchors.Length == 0 || anchors.Any(a => a.Key == Guid.Empty))
            throw new ArgumentException(null, nameof(anchors));
        var slots = CaptureOutcomeGroup.Signatures;
        // Compose only fixed SQL fragments. All values, including signature labels, remain EF parameters.
        var sql = FormattableStringFactory.Create(QueryText.Replace("/*slots*/", slots.Format, StringComparison.Ordinal)
            .Replace("/*args*/", string.Join(", ", Enumerable.Range(slots.ArgumentCount, 8).Select(i => "{" + i + "}")), StringComparison.Ordinal),
            [.. slots.GetArguments(), now, retentionHours, anchors.Select(a => a.Id).ToArray(), anchors.Select(a => a.Key).ToArray(),
                anchors.Select(a => a.Route).ToArray(), archive, ValidatedExtractionPlan.CurrentVersion, ValidatedExtractionPlan.EvidenceVersion]);
        return db.Database.SqlQuery<CaptureReadRow>(sql);
    }

    private const string QueryText = """
        WITH params(t, hours, anchor, k, route, archive, v2, v3) AS NOT MATERIALIZED (VALUES (/*args*/)),
        anchors AS (SELECT a.* FROM params p, unnest(p.anchor,p.k,p.route) a(id,key_id,is_route)),
        signatures AS (/*slots*/),
        target AS (
          SELECT x.access_key_id, x.agent, x.client_session_id, x.turn_id
          FROM public.session_capture_events x JOIN anchors p ON x.id=p.id AND x.access_key_id=p.key_id
          WHERE NOT p.is_route
          UNION ALL
          SELECT x.access_key_id, x.agent, x.client_session_id, x.turn_id
          FROM public.session_capture_turn_routes x JOIN anchors p ON x.id=p.id AND x.access_key_id=p.key_id
          WHERE p.is_route
        ),
        -- A user row owns a pair. An assistant is the anchor only while no user exists.
        messages AS (
          SELECT e.id, e.access_key_id, e.agent, e.client_session_id, e.session_id, e.turn_id, e.workspace_id,
            CASE WHEN e.phase='user' THEN e.id END uid,
            CASE WHEN e.phase='assistant' THEN e.id ELSE b.id END aid,
            least(e.created_at,b.created_at) received,
            least(coalesce(e.capture_expires_at,e.created_at + p.hours * interval '1 hour'),
                  coalesce(b.capture_expires_at,b.created_at + p.hours * interval '1 hour')) expires,
            e.result_code code, e.processing_stage stage, e.extraction_reason extraction,
            e.extractor_version ver, greatest(e.processed_at,b.processed_at) completed,
            e.status='failed' OR coalesce(b.status='failed',false) failed,
            e.status IN ('completed','failed') AND (b.id IS NULL OR b.status IN ('completed','failed')) done,
            e.status='processing' AND b.status='processing' AND e.lease_token=b.lease_token AND
                least(e.lease_until,b.lease_until)>p.t AND e.lease_until IS NOT NULL AND b.lease_until IS NOT NULL running,
            greatest(e.next_attempt_at,b.next_attempt_at) retry
          FROM public.session_capture_events e CROSS JOIN params p
          LEFT JOIN public.session_capture_events b ON b.access_key_id=e.access_key_id AND b.agent=e.agent
            AND b.client_session_id=e.client_session_id AND b.turn_id=e.turn_id AND b.phase<>e.phase
          WHERE (e.phase='user' OR b.id IS NULL)
            AND (b.id IS NULL OR (b.workspace_id=e.workspace_id AND b.session_id IS NOT DISTINCT FROM e.session_id))
            AND (p.archive OR e.created_at>=p.t-p.hours*interval '1 hour' OR e.capture_expires_at>p.t)
            AND (cardinality(p.k)=0 OR
                (e.access_key_id,e.agent,e.client_session_id,e.turn_id) IN (SELECT * FROM target))
        ), rounds AS (
          SELECT coalesce(r.id,m.id) id, r.id rid, m.uid,m.aid,m.access_key_id,m.agent,m.client_session_id,m.session_id,
            m.workspace_id,coalesce(r.created_at,m.received) received,least(r.expires_at,m.expires) expires,
            m.code,m.stage,m.extraction,m.ver,m.completed,m.failed,m.done,m.running,m.retry,
            r.initial_routing,r.recovery_action,r.state routing,m.uid IS NOT NULL has_user,m.aid IS NOT NULL has_assistant
          FROM messages m CROSS JOIN params p
          LEFT JOIN public.session_capture_turn_routes r ON r.access_key_id=m.access_key_id AND r.agent=m.agent
            AND r.client_session_id=m.client_session_id AND r.turn_id=m.turn_id
          WHERE (r.id IS NULL OR (r.state='promoted' AND r.workspace_id=m.workspace_id))
            AND (cardinality(p.k)=0 OR EXISTS (SELECT FROM anchors h WHERE h.key_id=m.access_key_id
              AND CASE WHEN h.is_route THEN r.id=h.id ELSE m.uid=h.id OR m.aid=h.id END))
          UNION ALL
          SELECT r.id,r.id,NULL,NULL,r.access_key_id,r.agent,r.client_session_id,NULL,
            r.workspace_id,r.created_at,r.expires_at,r.result_code,r.processing_stage,r.extraction_reason,NULL,NULL,
            r.state='failed',r.state IN ('failed','skipped') OR expired_window,false,
            r.next_attempt_at,r.initial_routing,r.recovery_action,CASE WHEN expired_window THEN 'skipped' ELSE r.state END,
            EXISTS(SELECT FROM public.session_capture_inbox_events i WHERE i.turn_route_id=r.id AND i.phase='user'),
            EXISTS(SELECT FROM public.session_capture_inbox_events i WHERE i.turn_route_id=r.id AND i.phase='assistant')
          FROM public.session_capture_turn_routes r CROSS JOIN params p
          CROSS JOIN LATERAL (SELECT NOT p.archive AND r.state='awaiting_workspace' AND
            (r.confirmation_until IS NULL OR r.confirmation_until<=p.t) AS expired_window) deadline
          WHERE r.state<>'promoted' AND (p.archive OR r.expires_at>p.t)
            AND (cardinality(p.k)=0 OR EXISTS (SELECT FROM anchors h WHERE h.is_route AND r.access_key_id=h.key_id AND r.id=h.id))
        ), classified AS (
          SELECT a.*, CASE WHEN NOT p.archive THEN w.name END label, s."Slots" slots,
            CASE WHEN a.failed AND a.code IS DISTINCT FROM 'saved' THEN 'failed'
              WHEN NOT a.done THEN CASE
                WHEN a.routing='awaiting_workspace' THEN 'awaitingWorkspace'
                WHEN NOT has_user THEN 'waitingUser' WHEN NOT has_assistant THEN 'waitingAssistant'
                WHEN a.running THEN 'processing'
                WHEN a.retry>p.t AND coalesce(a.routing,'pending') IN ('pending','promoted') THEN 'retry'
                WHEN a.routing='resolved' THEN 'handoff'
                WHEN a.routing IN ('resolving','pending','waiting_user') THEN 'routing' ELSE 'queued' END
              WHEN a.code='skipped_sensitive' THEN 'protected'
              WHEN a.code='skipped_incomplete' THEN 'incomplete'
              WHEN a.code='skipped_expired' THEN 'expired'
              WHEN a.code='workspace_no_match' THEN 'noMatch'
              WHEN a.code='workspace_ambiguous' THEN 'ambiguous'
              WHEN a.routing='skipped' AND a.code='skipped_no_new_memory' AND a.extraction='no_eligible_memory'
                THEN 'noEligible'
              WHEN a.code='skipped_no_new_memory' AND a.extraction='no_durable_knowledge'
                AND (a.routing='skipped' OR (a.ver IN (p.v2,p.v3) AND s."Slots"='')) THEN 'empty'
              WHEN a.ver IN (p.v2,p.v3) AND a.extraction IS NULL AND a.has_user AND a.has_assistant
                AND s."Slots"<>'' AND strpos(s."Slots",'?')=0
                AND (strpos(s."Slots",'same_turn')=0 OR
                  split_part(s."Slots",'same_turn',1) ~ '(^|,)(created|reused),')
                THEN CASE WHEN a.code='saved' AND strpos(s."Slots",'created')>0 THEN 'created'
                  WHEN a.code='skipped_no_new_memory' AND strpos(s."Slots",'created')=0 THEN
                    CASE WHEN s."Slots" ~ '^(reused|same_turn)(,(reused|same_turn))*$' THEN 'reuseOnly'
                      WHEN strpos(s."Slots",'reused')>0 THEN 'reuseWithExclusions' ELSE 'noneAccepted' END
                  ELSE 'unknown' END
              ELSE 'unknown' END status
          FROM rounds a CROSS JOIN params p
          LEFT JOIN public.access_keys k ON k.id=a.access_key_id AND k.revoked_at IS NULL
          LEFT JOIN public.workspaces w ON w.id=a.workspace_id
          LEFT JOIN signatures s ON s."Id"=a.uid
          WHERE (p.archive OR a.expires>p.t) AND a.code IS DISTINCT FROM 'skipped_unauthorized'
            AND (p.archive OR (k.id IS NOT NULL AND (a.workspace_id IS NULL OR (w.id IS NOT NULL AND EXISTS(
              SELECT FROM public.workspace_access_grants g WHERE g.access_key_id=k.id AND g.workspace_id=w.id)))))
        ), valid AS (
          SELECT c.*, CASE WHEN status IN ('created','reuseOnly','reuseWithExclusions','noneAccepted')
            THEN slots ELSE '' END actions FROM classified c
        )
        SELECT id AS "Id",rid AS "RouteId",uid AS "UserId",aid AS "AssistantId",access_key_id AS "KeyId",
          workspace_id AS "WorkspaceId",label AS "Label",
          CASE WHEN (SELECT archive FROM params) THEN ''
               ELSE jsonb_build_array(access_key_id,agent,client_session_id,session_id)::text END AS "GroupId",
          CASE WHEN agent IN ('codex','pi','thinkrail') THEN agent ELSE 'unknown' END AS "Source",
          initial_routing AS "InitialRouting", recovery_action AS "RecoveryAction",status AS "Status",actions AS "Slots",code AS "Code",stage AS "Stage",routing AS "Routing",
          has_user AS "HasUser",has_assistant AS "HasAssistant",NOT done AS "Waiting",
          received AS "Received",expires AS "Expires",completed AS "Completed",retry AS "Retry",
          regexp_count(actions,'created') AS "Created",regexp_count(actions,'reused|same_turn') AS "Reused",
          cardinality(string_to_array(actions,','))-regexp_count(actions,'created|reused|same_turn') AS "Excluded"
        FROM valid
        """;
}
