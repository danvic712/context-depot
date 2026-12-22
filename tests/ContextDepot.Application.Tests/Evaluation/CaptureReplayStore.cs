using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.AgentSessions.Enums;
using ContextDepot.Domain.Contexts;
using ContextDepot.Domain.Contexts.Enums;

namespace ContextDepot.Application.Tests.Evaluation;

/// <summary>In-memory persistence boundary for replay. Only the first commit of an event publishes records.</summary>
internal sealed class CaptureReplayStore
{
    internal const string Key = "orders.timeout";
    private const string Text = "orders 生产环境请求超时为 60 秒。";
    private readonly Guid workspace = Guid.CreateVersion7();
    internal List<ContextItem> Records { get; } = [];
    internal HashSet<Guid> Hits { get; } = [];
    internal Dictionary<Guid, CaptureCandidateOutcome[]> Receipts { get; } = [];

    internal ContextItem NewFact() => new(Guid.CreateVersion7(), workspace, ContextKind.Fact, Key, null,
        Text, DateTimeOffset.UnixEpoch);

    internal CapturedTurn Turn() => new(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.Empty, workspace,
        DateTimeOffset.UnixEpoch.AddMinutes(1), Text, "OK");

    internal ContextItem[] Recall(bool available)
    {
        Hits.Clear();
        if (!available) return [];
        Hits.UnionWith(Records.Select(x => x.Id));
        return Records.ToArray();
    }

    internal CaptureProcessingResult Commit(Guid eventId, Dictionary<int, PreparedCaptureContext> prepared,
        CaptureCandidateOutcome[] outcomes)
    {
        if (Receipts.TryAdd(eventId, outcomes))
            foreach (var created in outcomes.Where(x => x.Outcome == "created"))
                Records.Add(prepared[created.Index].Context);
        return new(SessionCaptureDisposition.Completed, Receipts[eventId].Any(x => x.Outcome == "created")
            ? "saved" : "skipped_no_new_memory");
    }
}
