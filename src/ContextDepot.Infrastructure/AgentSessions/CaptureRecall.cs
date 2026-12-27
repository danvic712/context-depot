using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.AgentSessions.Contracts;
using ContextDepot.Application.Reviews;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.SemanticRetrieval.Contracts;
using ContextDepot.Domain.Contexts.Enums;
using ContextDepot.Infrastructure.VectorStore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;

namespace ContextDepot.Infrastructure.AgentSessions;

/// <summary>Workspace-local, bounded recall. A truncated lane cannot establish absence of conflicting knowledge.</summary>
public sealed class CaptureRecall(ContextDepotDbContext db, ISemanticRetrievalRepository semantic,
    IOptions<PostgreSqlVectorStoreOptions> options, ILogger<CaptureRecall> logger, ICaptureMetrics? metrics = null)
{
    internal Dictionary<int, ReviewBasis> ReviewMatches { get; } = [];

    /// <summary>Keep degraded states distinct so repair during verification triggers a retry.</summary>
    internal async Task<CaptureCoverage> CoverageAsync(Guid workspace, string profile, DateTimeOffset now,
        bool recover, CancellationToken ct)
    {
        try
        {
            return await ReadCoverageAsync(workspace, profile, now, recover, ct);
        }
        catch (Npgsql.NpgsqlException) when (recover && !ct.IsCancellationRequested)
        {
            // At commit a failed recheck invalidates the snapshot and rolls back the transaction.
            logger.LogWarning("Vector coverage probe failed. Complete coverage cannot be established.");
            return new(CaptureCoverage.State.Failed, []);
        }
    }

    private async Task<CaptureCoverage> ReadCoverageAsync(Guid workspace, string profile, DateTimeOffset now,
        bool recover, CancellationToken ct)
    {
        var table = PostgreSqlVectorSqlBuilder.QuoteQualifiedName(options.Value.Schema,
            VectorCollectionNamePolicy.CreateContextCollectionName(profile));
        if (!await db.Database.SqlQuery<bool>($"SELECT to_regclass({table}) IS NOT NULL AS \"Value\"").SingleAsync(ct))
            return new(CaptureCoverage.State.Unavailable, []);
        if (recover)
            return CaptureCoverage.FromProbe(await GapQuery(db, table, workspace, now).ToArrayAsync(ct));
        // Identifier quoted by the same policy used by the vector store. Workspace remains parameterized.
        var sql = $$"""
            SELECT NOT EXISTS (SELECT 1 FROM public.context_items c WHERE c.workspace_id={0} AND c.status='Active'
            AND NOT EXISTS (SELECT 1 FROM {{table}} v WHERE v.workspace_id=c.workspace_id AND v.context_item_id=c.id)) AS "Value"
            """;
        return await db.Database.SqlQueryRaw<bool>(sql, workspace).SingleAsync(ct)
            ? new(CaptureCoverage.State.Complete, []) : new(CaptureCoverage.State.Unavailable, []);
    }

    /// <summary>The table identifier comes from the quoted profile collection name.</summary>
    internal static IQueryable<Guid?> GapQuery(ContextDepotDbContext db, string table, Guid workspace,
        DateTimeOffset now)
    {
        // Read ancestor slugs only for the fingerprint. Never widen the capture grant.
        var probe = $$"""
            WITH RECURSIVE lineage AS (
                SELECT id, parent_workspace_id, slug::text AS path, ARRAY[id] AS visited
                FROM public.workspaces WHERE id={0}
                UNION ALL
                SELECT p.id, p.parent_workspace_id, p.slug || '/' || l.path, l.visited || p.id
                FROM public.workspaces p JOIN lineage l ON p.id=l.parent_workspace_id
                WHERE NOT p.id=ANY(l.visited)
            )
            SELECT CASE WHEN v.context_item_id IS NULL THEN c.id END AS "Value"
            FROM public.context_items c LEFT JOIN {{table}} v
              ON v.workspace_id=c.workspace_id AND v.context_item_id=c.id
            WHERE c.workspace_id={0} AND c.status='Active'
              AND (c.valid_from IS NULL OR c.valid_from <= {1})
              AND (c.valid_until IS NULL OR c.valid_until > {1})
              AND (c.expires_at IS NULL OR c.expires_at > {1})
              AND (v.context_item_id IS NULL OR c.capture_fingerprint IS NULL OR
                   c.capture_fingerprint IS DISTINCT FROM
                   ((SELECT path FROM lineage WHERE parent_workspace_id IS NULL) || ':' || lower(v.embedding_input_hash)))
            ORDER BY c.id LIMIT {2}
            """;
        return db.Database.SqlQueryRaw<Guid?>(probe, workspace, now, CaptureCoverage.MaxGaps + 1);
    }

    internal async Task<CaptureCandidateOutcome> CompareAsync(Guid workspace, ValidatedMemoryCandidate candidate,
        float[]? vector, bool empty, DateTimeOffset now, CancellationToken ct, bool collectReview = false,
        CaptureCoverage? coverage = null, bool independentAttributes = false)
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        ReviewMatches.Remove(candidate.Index);
        CaptureCandidateOutcome Incomplete(bool truncated = false)
        {
            if (truncated) metrics?.Observe("recall", "truncated");
            metrics?.Observe("recall", "incomplete", started);
            if (collectReview) ReviewMatches[candidate.Index] = new(candidate.Index, CaptureReason.RecallIncomplete, null, [], true);
            return new(candidate.Index, "skipped", Reason: CaptureReason.RecallIncomplete);
        }
        if (coverage?.Incomplete == true) return Incomplete(coverage.Status == CaptureCoverage.State.Overflow);
        if (empty)
        {
            metrics?.Observe("recall", "empty", started);
            return new(candidate.Index, "created");
        }
        var properties = CaptureTerms.Split(candidate.Key);
        var words = CaptureTerms.Split(candidate.Summary);
        if (properties.Length == 0 || words.Length == 0) return Incomplete();
        var active = db.ContextItems.AsNoTracking().Where(x => x.WorkspaceId == workspace && x.Status == ContextStatus.Active);
        var ids = await active.Where(x => x.Key == candidate.Key).Select(x => x.Id).ToListAsync(ct);
        var exactCount = ids.Count;
        int propertyCount = 0, lexicalCount = 0, semanticCount = 0;
        // A legacy writer can leave a row unindexed during a rolling upgrade.
        var truncated = await active.AnyAsync(x => EF.Property<string[]>(x, "CaptureText") == null ||
            EF.Property<string[]>(x, "CaptureProperties") == null, ct);
        const int take = CaptureQualityPolicy.Limit + 1;
        foreach (var attributes in new[] { true, false })
        {
            var column = attributes ? "capture_properties" : "capture_text";
            var terms = attributes ? properties : words;
            var sql = $$"""
                SELECT id AS "Value" FROM public.context_items
                CROSS JOIN LATERAL (SELECT count(*) AS hits FROM unnest({{column}}) AS t(term)
                    WHERE t.term = ANY({3}::text[])) matches
                WHERE workspace_id={0} AND status='Active' AND key IS DISTINCT FROM {1}
                    AND (valid_from IS NULL OR valid_from <= {2}) AND (valid_until IS NULL OR valid_until > {2})
                    AND (expires_at IS NULL OR expires_at > {2})
                    AND {{column}} && {3}::text[]
                    AND hits >= least(2,cardinality({3}::text[]))
                ORDER BY hits DESC, id LIMIT {4}
                """;
            var lane = await db.Database.SqlQueryRaw<Guid>(sql, workspace, candidate.Key, now,
                terms, take).ToArrayAsync(ct);
            if (attributes) propertyCount = lane.Length;
            else lexicalCount = lane.Length;
            truncated |= lane.Length == take;
            ids.AddRange(lane.Take(take - 1));
        }
        if (vector is not null)
        {
            var related = await semantic.FindContextCandidatesAsync(new([workspace], null, take + 1, now,
                IncludeDocuments: false), vector, ct);
            var lane = related.Where(x => x.WorkspaceId == workspace && x.Similarity >= CaptureQualityPolicy.SemanticThreshold &&
                x.Context.Key != candidate.Key).Select(x => x.ContextItemId).ToArray();
            semanticCount = lane.Length;
            truncated |= lane.Length >= take;
            ids.AddRange(lane.Take(take - 1));
        }
        var merged = CaptureCoverage.Merge(ids, coverage?.Gaps);
        if (merged is null) return Incomplete(truncated: true);
        var matches = await active.Where(x => merged.Contains(x.Id)).ToArrayAsync(ct);
        truncated |= matches.Length != merged.Length;
        var degraded = vector is null;
        if (degraded && matches.Length == 0 && !truncated && CaptureQualityPolicy.Subject(candidate) is { } subject)
        {
            // Unkeyed records or a subject that cannot be grounded in old content block the lexical fallback.
            degraded = await db.Database.SqlQuery<bool>($"""
                SELECT EXISTS (SELECT 1 FROM public.context_items WHERE workspace_id={workspace} AND status='Active'
                    AND (key IS NULL OR strpos(key,'.') < 4 OR split_part(key,'.',1) IN ('project','user','default',{subject})
                    OR strpos(lower(content),split_part(key,'.',1))=0 OR strpos(lower(content),{subject})>0)) AS "Value"
                """).SingleAsync(ct);
        }
        logger.LogDebug("Capture recall exact={Exact} properties={Properties} lexical={Lexical} semantic={Semantic} degraded={Degraded} truncated={Truncated}",
            exactCount, propertyCount, lexicalCount, semanticCount, vector is null, truncated);
        List<Domain.Contexts.ContextItem>? blockers = collectReview ? [] : null;
        var result = CaptureQualityPolicy.Compare(candidate, matches, truncated, degraded, false, now, blockers,
            independentAttributes, metrics);
        if (truncated && vector is null) metrics?.Observe("recall", "degraded");
        metrics?.Observe("recall", truncated ? "incomplete" : vector is null ? "degraded" : "complete", started);
        if (collectReview && result.Outcome is "skipped" or "reused")
        {
            try
            {
                var targets = result.Outcome == "reused" ? matches.Where(x => x.Id == result.ContextId) : blockers!;
                var actual = targets.Where(x => Application.Reviews.ReviewPolicy.Current(x, now))
                    .OrderByDescending(x => x.Key == candidate.Key).ThenBy(x => x.Id).Take(6).ToArray();
                ReviewMatches[candidate.Index] = new(candidate.Index, result.Reason ?? result.Outcome, null,
                    actual.Take(5).ToDictionary(x => x.Id, Application.Reviews.ReviewPolicy.Snapshot), truncated || actual.Length > 5);
            }
            catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
            {
                ReviewMatches.Remove(candidate.Index);
                logger.LogWarning("Skipped optional review matching after {FailureType}", ex.GetType().Name);
            }
        }
        else ReviewMatches.Remove(candidate.Index);
        return result;
    }
}
