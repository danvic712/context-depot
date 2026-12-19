using ContextDepot.Application.Workspaces;
using ContextDepot.Application.SemanticRetrieval.Contracts;
using ContextDepot.Application.SemanticRetrieval.Dtos;
using Microsoft.Extensions.AI;
using ContextDepot.Application.Retrieval.Dtos;
using ContextDepot.Application.Contexts.Contracts;
using ContextDepot.Application.Contexts.Dtos;
using ContextDepot.Application.Workspaces.Contracts;
using ContextDepot.Application.Tests.Contexts;
using Moq;
using System.Text.Json;
using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.Bootstrap;
using ContextDepot.Application.Bootstrap.Dtos;
using ContextDepot.Application.Retrieval;
using ContextDepot.Domain.Contexts;
using ContextDepot.Domain.Contexts.Enums;
using Xunit.Abstractions;

namespace ContextDepot.Application.Tests.Evaluation;

/// <summary>Versioned synthetic inputs. Labels are consulted only after ranking.</summary>
public sealed class MemoryReplayTests(ITestOutputHelper output)
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    private static readonly Guid Space = new(1, 0, 0, new byte[8]);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Retrieval_v1(bool reverse)
    {
        using var input = typeof(MemoryReplayTests).Assembly.GetManifestResourceStream("session-memory-retrieval-v1.json")!;
        var fixture = JsonSerializer.Deserialize<Dictionary<string, string[][]>>(input)!;
        var paths = new Dictionary<Guid, string> { [Space] = "projects/orders" };
        var rows = fixture["documents"].Select((d, i) => new BootstrapContextCandidate(
            new Guid(i + 1, 1, 0, new byte[8]), Space, ContextKind.Fact, d[0], null, d[1], "[]", 50, null,
            ContextStatus.Active, VerificationStatus.Unknown, ProvenanceTrust.Unknown, SourceType.Agent,
            null, null, null, null, Now, Now, "{}")).ToArray();
        var groups = fixture["documents"].ToDictionary(x => x[0], x => x.Length == 3 ? x[2] : x[0]);
        if (reverse) Array.Reverse(rows);
        var repository = new Mock<IContextQueryRepository>();
        repository.Setup(x => x.FindLexicalContextCandidatesAsync(It.IsAny<ContextSearchQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(rows.Select(x => new ContextSearchCandidateRecord(x, paths[Space])).ToArray());
        var clock = new Mock<TimeProvider>();
        clock.Setup(x => x.GetUtcNow()).Returns(Now);
        var workspaces = new Mock<IWorkspaceAppService>();
        var root = new Guid(2, 0, 0, new byte[8]);
        workspaces.Setup(x => x.LoadTopologyAsync(It.IsAny<CancellationToken>())).ReturnsAsync(
            new WorkspaceTopology([new(root, null, "projects"), new(Space, root, "orders")]));
        var search = ContextQueryAppServiceTests.CreateService(repository, workspaces, clock: clock.Object);
        var recall = new List<double>();
        var precision = new List<double>();
        int first = 0, unanswered = 0, falseReturns = 0, empty = 0;
        foreach (var sample in fixture["queries"])
        {
            var query = sample[0];
            var lexical = RetrievalCandidateComposer.AnalyzeLexical(rows, [], paths, query, BootstrapQueryTokenizer.Tokenize(query));
            var ranked = RetrievalCandidateComposer.Compose(new(rows, [], [], []), lexical,
                new(paths, query, new(), new(CandidateSelectionKind.Search, true)), new(), new());
            var result = await search.SearchAsync(new ContextSearchRequest(query, Limit: 5, IncludeDocuments: false), default);
            var actual = result.Contexts.Select(x => groups[x.Key!]).ToArray();
            var top = await search.SearchAsync(new ContextSearchRequest(query, ["projects/orders"], Limit: 1, IncludeDocuments: false), default);
            Assert.Equal(actual.Take(1), top.Contexts.Select(x => groups[x.Key!]));
            output.WriteLine($"source={rows.Length} ranked={ranked.Contexts.Count()} returned={actual.Length}");
            var contexts = ranked.Contexts.Select(x => x.Context).Select(x => new ContextModel(
                x.Id, x.WorkspaceId, x.Kind, x.Key, x.Title, x.Content, [], x.Importance, x.Confidence,
                x.Status, x.VerificationStatus, x.ProvenanceTrust, x.SourceType, x.SourceAgent, x.SourceRef,
                x.SupersedesId, x.ExpiresAt, x.CreatedAt, x.UpdatedAt)).ToArray();
            var budget = new ContextBudgetAllocator().Allocate(contexts, [], 24,
                ranked.Contexts.ToDictionary(x => x.Context.Id, x => x.Score), null);
            Assert.InRange(budget.EstimatedTokens, 0, 24);
            var labels = sample.Skip(1).Distinct().ToArray();
            Assert.Equal(labels.FirstOrDefault(), budget.Contexts.Select(x => groups[x.Key!]).FirstOrDefault());
            output.WriteLine($"budgetCount={budget.Contexts.Count} tokens={budget.EstimatedTokens}");
            var hits = labels.Intersect(actual).Count();
            output.WriteLine($"{query} => {string.Join(",", actual)} hits={hits}/{labels.Length}");
            if (actual.Length > 0) precision.Add((double)hits / actual.Length);
            if (labels.Length == 0) { unanswered++; if (actual.Length > 0) falseReturns++; continue; }
            recall.Add((double)hits / labels.Length);
            if (actual.Length == 0) empty++;
            if (actual.FirstOrDefault() == labels[0]) first++;
        }
        output.WriteLine($"Recall@5={recall.Average():F3} Precision@5={precision.Average():F3} first={first}/{recall.Count} empty={empty} false={falseReturns}/{unanswered}");
        Assert.True(recall.Average() >= .90 && precision.Average() >= .80);
        Assert.Equal(recall.Count, first);
        Assert.Equal(0, falseReturns);
        Assert.Equal(0, empty);

        // Force the semantic branch with an empty lexical result and one in-scope vector hit.
        var generator = new Mock<IEmbeddingGenerator<string, Embedding<float>>>();
        generator.Setup(x => x.GenerateAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<EmbeddingGenerationOptions>(),
            It.IsAny<CancellationToken>())).ReturnsAsync(new GeneratedEmbeddings<Embedding<float>>([new(new[] { 1f, 0f, 0f })]));
        var semantic = new Mock<ISemanticRetrievalRepository>();
        var database = rows.Single(x => x.Key == "store.primary");
        semantic.Setup(x => x.FindContextCandidatesAsync(It.Is<SemanticCandidateQuery>(q =>
            q.WorkspaceIds != null && q.WorkspaceIds.Contains(Space)), It.IsAny<ReadOnlyMemory<float>>(),
            It.IsAny<CancellationToken>())).ReturnsAsync([new SemanticContextCandidateRecord(database, 0.95)]);
        repository.Setup(x => x.FindLexicalContextCandidatesAsync(It.IsAny<ContextSearchQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        var hybrid = ContextQueryAppServiceTests.CreateService(repository, workspaces,
            semantic, generator, clock: clock.Object);
        var fallback = await hybrid.SearchAsync(new ContextSearchRequest("persistence engine", ["projects/orders"],
            Limit: 1, IncludeDocuments: false), default);
        Assert.Equal(database.Id, Assert.Single(fallback.Contexts).ContextId);
        generator.Verify(x => x.GenerateAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<EmbeddingGenerationOptions>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void Missing_vector_baseline_abstains_on_grounded_equivalent_timeout()
    {
        const string key = "orders.prod.timeout", text = "orders 生产环境请求超时为 60000 毫秒。";
        var item = new ValidatedMemoryCandidate(0, "fact", key, text, [new(0, text.Length, text)]);
        var old = new ContextItem(Guid.NewGuid(), Space, ContextKind.Fact, key, null, "orders 生产环境请求超时为 60 秒。", Now);
        var degraded = CaptureQualityPolicy.Compare(item, [old], false, true, false, Now);
        var complete = CaptureQualityPolicy.Compare(item, [old], false, false, false, Now);
        output.WriteLine($"degraded={degraded.Outcome}/{degraded.Reason} complete={complete.Outcome}");
        Assert.Equal("skipped", degraded.Outcome);
        Assert.Equal(old.Id, complete.ContextId);
    }
}
