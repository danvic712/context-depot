using ContextDepot.Application.ActivityRecords.Dtos;
using ContextDepot.Application.Reviews;
using ContextDepot.Application.Shared.Exceptions;

namespace ContextDepot.Application.ActivityRecords;

/// <summary>One authorized review group, usable only inside its discovery transaction.</summary>
public sealed class CaptureReviewSession(CaptureReview state, Guid? requested, Guid? linked,
    Func<Task<(bool Created, CaptureReview Review)>> discover)
{
    /// <summary>Open only the original issue. Navigation never starts discovery.</summary>
    public CaptureReviewResponse Resolve()
    {
        if (state.State != "linked" || requested == null || requested != linked)
            throw new ContextDepotApplicationException(ApplicationErrorCodes.AgentCallNotFound);
        return new("resolved", requested);
    }

    /// <summary>Replay an existing link or require a verified association before committing discovery.</summary>
    public async Task<CaptureReviewResponse> SubmitAsync()
    {
        if (state.State == "linked") return new("linked", Review: state);
        if (state.State != "eligible") throw ReviewPolicy.Conflict();
        var result = await discover();
        if (result.Review.State != "linked") throw ReviewPolicy.Conflict();
        return new(result.Created ? "created" : "linked", Review: result.Review);
    }
}
