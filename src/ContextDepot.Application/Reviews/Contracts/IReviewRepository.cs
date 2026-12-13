using ContextDepot.Application.Reviews.Dtos;
using ContextDepot.Domain.Contexts;
using ContextDepot.Domain.Reviews;

namespace ContextDepot.Application.Reviews.Contracts;

/// <summary>Workspace-bound review storage and protected leases. A transaction includes both knowledge and decision.</summary>
public interface IReviewRepository
{
    /// <summary>Run work and commit all pending writes together, retrying serialization conflicts.</summary>
    Task<T> AtomicAsync<T>(Func<Task<T>> action, CancellationToken ct);
    /// <summary>Read the workspace knowledge revision.</summary>
    Task<long> RevisionAsync(Guid workspace, CancellationToken ct);
    /// <summary>Require the target in the requested scope.</summary>
    Task<ContextItem> ItemAsync(Guid id, Guid? workspace, CancellationToken ct);
    /// <summary>Read up to fifty current items plus a continuation probe.</summary>
    Task<ContextItem[]> BatchAsync(Guid workspace, Guid? after, DateTimeOffset now, CancellationToken ct);
    /// <summary>Find current candidates for comparison, with one overflow probe.</summary>
    Task<ContextItem[]> MatchesAsync(Guid workspace, string text, string? candidateKey, DateTimeOffset now, CancellationToken ct);
    /// <summary>Load an authorized issue with its decision history.</summary>
    Task<ReviewIssue?> FindAsync(Guid id, CancellationToken ct);
    /// <summary>Aggregate authorized due counts without materializing knowledge.</summary>
    Task<ReviewSummary> CountsAsync(ReviewFilter filter, DateTimeOffset now, CancellationToken ct);
    /// <summary>Load a bounded, ordered window of visible issues.</summary>
    Task<ReviewIssue[]> PageAsync(ReviewFilter filter, DateTimeOffset now, int skip, int take, CancellationToken ct);
    /// <summary>Resolve at most twenty-one ordered matches per scan item in one batch.</summary>
    Task<Dictionary<Guid, ContextItem[]>> ScanMatchesAsync(Guid workspace, Guid[] ids, DateTimeOffset now, CancellationToken ct);
    /// <summary>Stage unseen scan fingerprints and return the number added.</summary>
    Task<int> InsertScanAsync(Guid workspace, ReviewIssue[] issues, CancellationToken ct);
    /// <summary>Stage one issue or reconcile its existing fingerprint.</summary>
    Task<ReviewReported> InsertAsync(ReviewIssue issue, CancellationToken ct);
    /// <summary>Reauthorize and read the minimum available evidence.</summary>
    Task<ReviewEvidence> EvidenceAsync(ReviewIssue issue, DateTimeOffset now, CancellationToken ct);
    /// <summary>Flush the decision and optional replacement in the current transaction.</summary>
    Task SaveAsync(ContextItem? item, CancellationToken ct);
    /// <summary>Protect an opaque review cursor or proof.</summary>
    string Seal(string value);
    /// <summary>Authenticate and decode a protected review value.</summary>
    string Open(string token);
}
