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
        var now = DateTimeOffset.UtcNow;
        ContextItem Item(string text) => new(Guid.NewGuid(), space, ContextKind.Decision, null, null, text, now);
        var target = Item("orders 生产环境请求超时为 60 秒。");
        var items = Enumerable.Range(0, 125).Select(_ => Item("orders 开发环境请求超时为 30 秒。"))
            .Concat(Enumerable.Range(0, 125).Select(n => Item($"orders-worker{n} 生产环境请求超时为 90 秒。")))
            .Append(target).Append(Item("部署说明")).ToArray();
        if (reverse) Array.Reverse(items);
        var candidates = items.AsQueryable().WhereRetrievableAt(now).OrderForQuery("orders 生产环境请求超时").Take(100);
        Assert.Equal(target.Id, candidates.First().Id);
        Assert.Empty(items.AsQueryable().OrderForQuery("projects/inventory"));
    }
}
