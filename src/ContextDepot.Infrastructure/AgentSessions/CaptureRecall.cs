using ContextDepot.Application.AgentSessions;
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
    IOptions<PostgreSqlVectorStoreOptions> options, ILogger<CaptureRecall> logger)
{
    internal Dictionary<int, ReviewBasis> ReviewMatches { get; } = [];

    internal async Task<bool> CoveredAsync(Guid workspace, string profile, CancellationToken ct)
    {
        var table = PostgreSqlVectorSqlBuilder.QuoteQualifiedName(options.Value.Schema,
            VectorCollectionNamePolicy.CreateContextCollectionName(profile));
        if (!await db.Database.SqlQuery<bool>($"SELECT to_regclass({table}) IS NOT NULL AS \"Value\"").SingleAsync(ct))
            return false;
        // Identifier quoted by the same policy used by the vector store. Workspace remains parameterized.
        var sql = $$"""
            SELECT NOT EXISTS (SELECT 1 FROM public.context_items c WHERE c.workspace_id={0} AND c.status='Active'
            AND NOT EXISTS (SELECT 1 FROM {{table}} v WHERE v.workspace_id=c.workspace_id AND v.context_item_id=c.id)) AS "Value"
            """;
        return await db.Database.SqlQueryRaw<bool>(sql, workspace).SingleAsync(ct);
    }

    internal async Task<CaptureCandidateOutcome> CompareAsync(Guid workspace, ValidatedMemoryCandidate candidate,
        float[]? vector, bool empty, DateTimeOffset now, CancellationToken ct, bool collectReview = false)
    {
        if (empty) return new(candidate.Index, "created");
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
            var terms = CaptureTerms.Split(attributes ? candidate.Key : candidate.Summary);
            if (terms.Length == 0) continue;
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
        var matches = await active.Where(x => ids.Contains(x.Id)).ToArrayAsync(ct);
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
        var result = CaptureQualityPolicy.Compare(candidate, matches, truncated, degraded, false, now);
        if (collectReview && result.Outcome == "skipped")
        {
            try
            {
                var actual = matches.Where(x => Application.Reviews.ReviewPolicy.Current(x, now) &&
                    CaptureQualityPolicy.Compare(candidate, [x], false, false, false, now).Reason == result.Reason)
                    .OrderByDescending(x => x.Key == candidate.Key).ThenBy(x => x.Id).Take(6).ToArray();
                ReviewMatches[candidate.Index] = new(candidate.Index, result.Reason!, null,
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
