using System.Security.Cryptography;
using System.Text.Json;
using ContextDepot.Application.ActivityRecords;
using ContextDepot.Application.ActivityRecords.Dtos;
using ContextDepot.Application.Reviews;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Domain.AgentSessions;
using ContextDepot.Domain.Reviews;
using ContextDepot.Infrastructure.ActivityRecords;
using ContextDepot.Infrastructure.AgentSessions;
using Microsoft.EntityFrameworkCore;

namespace ContextDepot.Infrastructure.Repositories;

internal sealed partial class CaptureActivityRepository
{
    private const string Submit = "capture-review-submit";
    private const string Resolve = "capture-review-resolve";

    private async Task<CaptureReview> ReviewState(SessionCaptureEvent user, CaptureLocator locator, DateTimeOffset now,
        CancellationToken ct, string? expectedBasis = null)
    {
        var slot = locator.Candidate!.Value;
        try
        {
            var mapped = reviews.LinkedIssue(user, slot);
            var issues = db.Set<ReviewIssue>().AsNoTracking().Include(x => x.Targets).ThenInclude(x => x.Context)
                .Where(x => x.WorkspaceId == user.WorkspaceId && x.SourceAccessKeyId == user.AccessKeyId && x.Source == "capture");
            var issue = mapped.HasValue
                ? await issues.SingleOrDefaultAsync(x => x.Id == mapped, ct)
                : await issues.SingleOrDefaultAsync(x => x.UserEventId == user.Id && x.CandidateIndices != null && x.CandidateIndices.Contains(slot), ct);
            if (issue == null && !mapped.HasValue)
            {
                await foreach (var pending in reviews.PendingAsync(user, ct, slot))
                {
                    issue = await issues.SingleOrDefaultAsync(x => x.Fingerprint == pending.Fingerprint, ct);
                    if (issue != null) break;
                    return CaptureReviewPolicy.Pending(pending, expectedBasis, (id, basis) =>
                        links.Seal(Submit, locator with { Confirmation = id, Basis = basis }));
                }
            }
            if (issue == null) return new("unavailable");
            var evidence = await reviews.ReadAsync(issue, now, ct);
            return CaptureReviewPolicy.Linked(issue, evidence, now, locator.Until, until =>
                links.Seal(Resolve, locator with { Issue = issue.Id, Until = until }));
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or
            ContextDepotApplicationException { ErrorCode: ApplicationErrorCodes.ContextNotFound })
        {
            return new("unavailable");
        }
    }

    /// <inheritdoc />
    public Task<CaptureReviewResponse> InReviewTransactionAsync(CaptureReviewRequest request,
        Func<CaptureReviewSession, Task<CaptureReviewResponse>> operation, CancellationToken ct) =>
        WithDatabaseErrors(() => reviewRepository.AtomicAsync<CaptureReviewResponse>(async () =>
        {
            var now = await SessionCaptureLocks.NowAsync(db, ct);
            var resolve = request.ReviewRef != null;
            var locator = links.Read(resolve ? Resolve : Submit, (resolve ? request.ReviewRef : request.RequestRef)!, now) ?? throw Missing();
            if (!resolve && (locator.Confirmation != request.RequestId || locator.Basis == null)) throw ReviewPolicy.Conflict();
            var settings = options.CurrentValue;
            if (!settings.Enabled || !settings.AllowActivityEvidence || locator.Candidate is not int slot ||
                !await reviews.HasEvidenceAccessAsync(ct)) throw Missing();
            var row = await Authorized(locator, now, settings, ct);
            var decision = row.Conclusion().Candidates?.SingleOrDefault(x => x.Index == slot && CaptureReviewPolicy.CanReview(x)) ?? throw Missing();
            var user = await db.SessionCaptureEvents.Where(reviews.WithinRetention(now))
                .SingleOrDefaultAsync(x => x.Id == row.UserId && x.WorkspaceId == row.WorkspaceId && x.AccessKeyId == row.KeyId &&
                    x.Phase == "user" && x.Status == "completed", ct) ?? throw Missing();
            if (locator.Revision != CaptureActivityTimeline.Revision(row, user.ExtractionPlanHash) || reviews.Diagnose(user, decision) == null)
                throw Missing();
            var state = await ReviewState(user, locator, now, ct, locator.Basis);
            var observed = await CheckAccessAsync(state);
            var issue = state.ReviewRef == null ? null : links.Read(Resolve, state.ReviewRef, observed)?.Issue;
            return await operation(new CaptureReviewSession(state, locator.Issue, issue, async () =>
            {
                var receipt = await reviews.DiscoverAsync(user.Id, reviewRepository, ct, slot) ?? throw ReviewPolicy.Conflict();
                await db.SaveChangesAsync(ct);
                var linked = await ReviewState(user, locator, await SessionCaptureLocks.NowAsync(db, ct), ct);
                await CheckAccessAsync(linked);
                return (receipt.Created, linked);
            }));

            async Task<DateTimeOffset> CheckAccessAsync(CaptureReview review)
            {
                if (!await reviews.HasEvidenceAccessAsync(ct)) throw Missing();
                var current = await SessionCaptureLocks.NowAsync(db, ct);
                if (current >= locator.Until || current >= review.Until || !options.CurrentValue.Enabled ||
                    !options.CurrentValue.AllowActivityEvidence || !reviews.Enabled) throw Missing();
                return current;
            }
        }, ct), ct);
}
