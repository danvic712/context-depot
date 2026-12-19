using ContextDepot.Application.Bootstrap;
using ContextDepot.Application.Bootstrap.Dtos;
using ContextDepot.Application.Contexts.Dtos;
using ContextDepot.Application.Retrieval;
using ContextDepot.Domain.Contexts;
using ContextDepot.Domain.Contexts.Enums;
using ContextDepot.Infrastructure.Repositories;

namespace ContextDepot.Infrastructure.Tests;

public sealed class MemoryRetrievalTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Target_survives_candidate_limit_even_when_input_order_changes(bool reverse)
    {
        var space = Guid.NewGuid();
        var now = DateTimeOffset.UnixEpoch;
        ContextItem Item(string text) => new(Guid.NewGuid(), space, ContextKind.Decision, null, null, text, now);
        var target = Item("orders 生产环境请求超时为 60 秒。");
        var expired = Item("orders 生产环境请求超时为 120 秒。");
        expired.SetValidity(null, null, now);
        var items = Enumerable.Range(0, 125).Select(_ => Item("orders 开发环境请求超时为 30 秒。"))
            .Concat(Enumerable.Range(0, 125).Select(n => Item($"orders-worker{n} 生产环境请求超时为 90 秒。")))
            .Append(target).Append(expired).Append(Item("部署说明")).ToArray();
        foreach (var worker in items.Where(x => x.Content.StartsWith("orders-worker", StringComparison.Ordinal)))
            worker.SetQuality(90, null);
        if (reverse) Array.Reverse(items);
        const string query = "orders 生产环境请求超时";
        var eligible = items.AsQueryable().WhereRetrievableAt(now).OrderForQuery(query).ToArray();
        Assert.Equal(251, eligible.Length);
        Assert.DoesNotContain(expired, eligible);
        var candidates = eligible.Take(100).Select(x => new BootstrapContextCandidate(
            x.Id, space, x.Kind, x.Key, x.Title, x.Content, x.TagsJson, x.Importance, x.Confidence, x.Status,
            x.VerificationStatus, x.ProvenanceTrust, x.SourceType, x.SourceAgent, x.SourceRef, x.SupersedesId,
            x.ExpiresAt, now, now, x.MetadataJson)).ToArray();
        Assert.Equal(target.Id, candidates.First().Id);
        var paths = new Dictionary<Guid, string> { [space] = "projects/orders" };
        var lexical = RetrievalCandidateComposer.AnalyzeLexical(candidates, [], paths, query,
            BootstrapQueryTokenizer.Tokenize(query));
        var scope = RequestTimeout.Query(query);
        var ranked = RetrievalCandidateComposer.Compose(new(candidates, [], [], []), lexical,
            new(paths, query, new(), new(CandidateSelectionKind.Search, true), Target: scope), new(), new());
        var models = ranked.Contexts.Select(x => x.Context).Select(x => new ContextModel(
            x.Id, x.WorkspaceId, x.Kind, x.Key, x.Title, x.Content, [], x.Importance, x.Confidence,
            x.Status, x.VerificationStatus, x.ProvenanceTrust, x.SourceType, x.SourceAgent, x.SourceRef,
            x.SupersedesId, x.ExpiresAt, x.CreatedAt, x.UpdatedAt)).ToArray();
        Assert.True(models.Length > 1);
        var scores = ranked.Contexts.ToDictionary(x => x.Context.Id, x => x.Score);
        var allocator = new ContextBudgetAllocator();
        var one = allocator.Allocate(models, [], 24, scores, null, scope);
        Assert.Equal(target.Id, Assert.Single(one.Contexts).Id);
        Assert.Empty(allocator.Allocate(models, [], one.EstimatedTokens - 1, scores, null, scope).Contexts);
        Assert.Empty(items.AsQueryable().OrderForQuery("projects/inventory"));
    }
}
